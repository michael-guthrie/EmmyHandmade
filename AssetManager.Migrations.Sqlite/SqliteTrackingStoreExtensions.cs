using AssetManager.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Migrations.Sqlite;

public static class SqliteTrackingStoreExtensions
{
    /// <summary>
    /// Configures <see cref="TrackingStore"/> for SQLite with this assembly's migrations. Use this
    /// rather than a bare <c>UseSqlite</c>, or EF Core looks for migrations in the wrong assembly.
    /// </summary>
    public static DbContextOptionsBuilder<TrackingStore> UseSqliteTrackingStore(
        this DbContextOptionsBuilder<TrackingStore> builder, string connectionString)
    {
        builder.UseSqlite(connectionString, sqlite =>
            sqlite.MigrationsAssembly(typeof(SqliteTrackingStoreExtensions).Assembly.GetName().Name));
        return builder;
    }

    /// <inheritdoc cref="UseSqliteTrackingStore(DbContextOptionsBuilder{TrackingStore}, string)"/>
    public static DbContextOptionsBuilder UseSqliteTrackingStore(
        this DbContextOptionsBuilder builder, string connectionString)
    {
        builder.UseSqlite(connectionString, sqlite =>
            sqlite.MigrationsAssembly(typeof(SqliteTrackingStoreExtensions).Assembly.GetName().Name));
        return builder;
    }
}
