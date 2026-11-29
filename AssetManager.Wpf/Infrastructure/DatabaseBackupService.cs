using System.IO;
using AssetManager.Core.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Infrastructure;

/// <summary>
/// The File &rsaquo; Export data command.
///
/// <para>The SQL Server version ran <c>BACKUP DATABASE</c>. With SQLite the equivalent is the
/// online backup API, which copies the live database page by page into a new file while keeping
/// it consistent, even if a write happens during the copy. The result is an ordinary SQLite
/// database: to restore it, close the app and copy it over the data file.</para>
///
/// <para>The copy is written next to the chosen path first and moved into place only once it is
/// complete, so a failure never leaves a truncated file that looks like a valid backup.</para>
/// </summary>
public sealed class DatabaseBackupService
{
    private readonly IDbContextFactory<TrackingStore> _dbFactory;

    public DatabaseBackupService(IDbContextFactory<TrackingStore> dbFactory) => _dbFactory = dbFactory;

    public string SuggestedFileName => $"AssetManagerData_{DateTime.Now:yyyy-MM-dd_HHmm}.db";

    /// <summary>
    /// Backs the database up to <paramref name="destinationPath"/>, replacing any file there.
    /// Throws <see cref="BackupFailedException"/> on failure.
    /// </summary>
    public async Task BackupAsync(string destinationPath, CancellationToken ct = default)
    {
        string sourceConnectionString;
        await using (var db = await _dbFactory.CreateDbContextAsync(ct))
        {
            sourceConnectionString = db.Database.GetConnectionString()
                ?? throw new BackupFailedException("The database connection string is not set.");
        }

        var sourcePath = new SqliteConnectionStringBuilder(sourceConnectionString).DataSource;
        if (string.Equals(
                Path.GetFullPath(sourcePath),
                Path.GetFullPath(destinationPath),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new BackupFailedException(
                "That is the app's own data file. Choose a different file for the backup.");
        }

        var tempPath = destinationPath + ".partial";

        try
        {
            await Task.Run(() => Copy(sourceConnectionString, tempPath), ct);
            File.Move(tempPath, destinationPath, overwrite: true);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            TryDelete(tempPath);
            throw new BackupFailedException(
                $"Could not write the backup to '{destinationPath}'." +
                Environment.NewLine + Environment.NewLine + ex.Message,
                ex);
        }
    }

    private static void Copy(string sourceConnectionString, string destinationPath)
    {
        TryDelete(destinationPath);

        using var source = new SqliteConnection(sourceConnectionString);
        source.Open();

        // Pooling off, so the file handle is released as soon as this method returns and the
        // finished file can be moved into place.
        using var destination = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            Pooling = false,
        }.ToString());
        destination.Open();

        source.BackupDatabase(destination);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort: a leftover .partial file is harmless and is replaced next time.
        }
    }
}

public class BackupFailedException : Exception
{
    public BackupFailedException(string message, Exception? inner = null) : base(message, inner) { }
}
