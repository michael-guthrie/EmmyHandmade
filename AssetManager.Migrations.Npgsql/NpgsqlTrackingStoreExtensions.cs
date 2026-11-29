using AssetManager.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Migrations.Npgsql;

public static class NpgsqlTrackingStoreExtensions
{
    /// <summary>
    /// Configures <see cref="TrackingStore"/> for PostgreSQL with this assembly's migrations. Use
    /// this rather than a bare <c>UseNpgsql</c>, or EF Core looks for migrations in the wrong
    /// assembly.
    /// </summary>
    public static DbContextOptionsBuilder<TrackingStore> UseNpgsqlTrackingStore(
        this DbContextOptionsBuilder<TrackingStore> builder, string connectionString)
    {
        builder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsAssembly(typeof(NpgsqlTrackingStoreExtensions).Assembly.GetName().Name));
        return builder;
    }

    /// <inheritdoc cref="UseNpgsqlTrackingStore(DbContextOptionsBuilder{TrackingStore}, string)"/>
    public static DbContextOptionsBuilder UseNpgsqlTrackingStore(
        this DbContextOptionsBuilder builder, string connectionString)
    {
        builder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsAssembly(typeof(NpgsqlTrackingStoreExtensions).Assembly.GetName().Name));
        return builder;
    }
}
