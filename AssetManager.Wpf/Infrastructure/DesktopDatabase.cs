using System.IO;
using Microsoft.Data.Sqlite;

namespace AssetManager.Infrastructure;

/// <summary>
/// Where the desktop app keeps its data: one SQLite file, private to the Windows user.
///
/// <para>This replaces LocalDB. Nothing has to be installed alongside the app, no service runs,
/// and the file is an ordinary SQLite database that any SQLite tool on the same machine can open.
/// EF Core migrations create it on first launch.</para>
/// </summary>
public static class DesktopDatabase
{
    /// <summary>
    /// Expands environment variables in the file path (so <c>%LOCALAPPDATA%</c> works in
    /// appsettings.json), makes a relative path relative to the app's folder, and creates the
    /// folder that will hold the file.
    /// </summary>
    public static string PrepareConnectionString(string connectionString)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);

        var dataSource = builder.DataSource;
        if (string.IsNullOrWhiteSpace(dataSource) ||
            dataSource == ":memory:" ||
            builder.Mode == SqliteOpenMode.Memory)
        {
            return builder.ToString();
        }

        dataSource = Environment.ExpandEnvironmentVariables(dataSource);
        if (!Path.IsPathRooted(dataSource))
        {
            dataSource = Path.Combine(AppContext.BaseDirectory, dataSource);
        }

        var folder = Path.GetDirectoryName(dataSource);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        builder.DataSource = dataSource;
        return builder.ToString();
    }
}
