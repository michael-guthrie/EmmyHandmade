using System.IO;
using AssetManager.Core.Data;
using AssetManager.Core.Data.Import;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Infrastructure;

/// <summary>
/// Brings the old app's data across: opens its SQL Server LocalDB database file (.mdf) and hands
/// it to <see cref="LegacyDataImporter"/>, which copies every row into this app's SQLite file.
///
/// <para>The old file is never changed. Attaching an .mdf to a newer SQL Server version upgrades
/// it in place, after which older versions can't open it, so a file that isn't already attached
/// is copied to a temporary folder first and the copy is attached, read, detached and deleted.
/// A file LocalDB already has attached is read where it is.</para>
///
/// <para>This needs LocalDB, which the old app required, so any machine that ran it has it.</para>
/// </summary>
public sealed class LegacyImportService
{
    private const string LocalDb = @"(localdb)\MSSQLLocalDB";

    private readonly IDbContextFactory<TrackingStore> _dbFactory;

    public LegacyImportService(IDbContextFactory<TrackingStore> dbFactory) => _dbFactory = dbFactory;

    /// <summary>
    /// Where the old app most likely kept its data, or null if no file was found. It created
    /// <c>Data\AssetManager.mdf</c> beside its program files, which ClickOnce put under
    /// <c>%LOCALAPPDATA%\Apps\2.0</c>; the most recently written one is the newest install's.
    /// </summary>
    public string? FindLikelyOldDatabase()
    {
        var clickOnceRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Apps", "2.0");
        if (!Directory.Exists(clickOnceRoot)) return null;

        try
        {
            return new DirectoryInfo(clickOnceRoot)
                .EnumerateFiles("AssetManager.mdf", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                })
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault()?.FullName;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>True if this app's database has nothing of the user's own yet, so an import is allowed.</summary>
    public async Task<bool> CanImportAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        return !await LegacyDataImporter.HasUserDataAsync(db, ct);
    }

    /// <summary>Copies everything from the old database file into this app's database.</summary>
    /// <exception cref="LegacyImportException">The import was refused or the file couldn't be read. Nothing changed.</exception>
    public async Task<LegacyImportResult> ImportAsync(string mdfPath, CancellationToken ct = default)
    {
        mdfPath = Path.GetFullPath(mdfPath);
        if (!File.Exists(mdfPath))
        {
            throw new LegacyImportException($"The file {mdfPath} doesn't exist.");
        }

        LegacyImportResult result;
        var attachedAs = await FindAttachedDatabaseAsync(mdfPath, ct);
        if (attachedAs is not null)
        {
            result = await ImportFromAsync(Connect(attachedAs), ct);
        }
        else
        {
            result = await ImportFromCopyAsync(mdfPath, ct);
        }

        // Put back any starter units or ingredients the old database didn't have, as startup does.
        await using (var db = await _dbFactory.CreateDbContextAsync(ct))
        {
            await SeedData.EnsureSeededAsync(db, ct);
        }

        return result;
    }

    private async Task<LegacyImportResult> ImportFromAsync(string connectionString, CancellationToken ct)
    {
        await using var source = new SqlConnection(connectionString);
        await OpenAsync(source, ct);
        await using var target = await _dbFactory.CreateDbContextAsync(ct);
        return await LegacyDataImporter.ImportAsync(source, target, ct);
    }

    private async Task<LegacyImportResult> ImportFromCopyAsync(string mdfPath, CancellationToken ct)
    {
        var databaseName = "AssetManagerImport_" + Guid.NewGuid().ToString("N");
        var folder = Path.Combine(Path.GetTempPath(), databaseName);
        Directory.CreateDirectory(folder);

        try
        {
            var copy = Path.Combine(folder, Path.GetFileName(mdfPath));
            File.Copy(mdfPath, copy);

            // EF6 named the log <name>_log.ldf. Without it SQL Server builds a new log, which
            // works as long as the old app shut down cleanly; with it, nothing is lost either way.
            var log = Path.Combine(
                Path.GetDirectoryName(mdfPath)!, Path.GetFileNameWithoutExtension(mdfPath) + "_log.ldf");
            if (File.Exists(log))
            {
                File.Copy(log, Path.Combine(folder, Path.GetFileName(log)));
            }

            var builder = new SqlConnectionStringBuilder(Connect(databaseName))
            {
                AttachDBFilename = copy,
            };

            try
            {
                return await ImportFromAsync(builder.ConnectionString, ct);
            }
            finally
            {
                await DetachAsync(databaseName);
            }
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (IOException) { /* A temp folder left behind is harmless. */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>The name LocalDB has the file attached under, if it has.</summary>
    private static async Task<string?> FindAttachedDatabaseAsync(string mdfPath, CancellationToken ct)
    {
        await using var master = new SqlConnection(Connect("master"));
        await OpenAsync(master, ct);

        await using var command = master.CreateCommand();
        command.CommandText = """
            SELECT DB_NAME(database_id) FROM sys.master_files
            WHERE type = 0 AND physical_name = @path AND DB_NAME(database_id) IS NOT NULL
            """;
        command.Parameters.AddWithValue("@path", mdfPath);
        return await command.ExecuteScalarAsync(ct) as string;
    }

    private static async Task DetachAsync(string databaseName)
    {
        SqlConnection.ClearAllPools();
        try
        {
            await using var master = new SqlConnection(Connect("master"));
            await master.OpenAsync();
            await using var command = master.CreateCommand();
            command.CommandText = $"""
                IF DB_ID(@name) IS NOT NULL
                BEGIN
                    ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    EXEC sp_detach_db @dbname = @name;
                END
                """;
            command.Parameters.AddWithValue("@name", databaseName);
            await command.ExecuteNonQueryAsync();
        }
        catch (SqlException)
        {
            // Left attached, LocalDB marks it missing once the temp folder goes. Harmless.
        }
    }

    private static string Connect(string database) => new SqlConnectionStringBuilder
    {
        DataSource = LocalDb,
        InitialCatalog = database,
        IntegratedSecurity = true,
        Encrypt = SqlConnectionEncryptOption.Optional,
        ConnectTimeout = 60, // LocalDB can take a while to start its instance.
    }.ConnectionString;

    private static async Task OpenAsync(SqlConnection connection, CancellationToken ct)
    {
        try
        {
            await connection.OpenAsync(ct);
        }
        catch (SqlException ex)
        {
            throw new LegacyImportException(
                "Could not open the old database with SQL Server LocalDB. The old app needed LocalDB, " +
                "so this has to run on a computer where the old app worked." + Environment.NewLine + ex.Message, ex);
        }
    }
}
