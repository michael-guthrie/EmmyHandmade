using AssetManager.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AssetManager.Migrations.Npgsql;

/// <summary>
/// Lets <c>dotnet ef</c> build a PostgreSQL <see cref="TrackingStore"/> without starting the web
/// app. Generating a migration never connects; <c>dotnet ef database update</c> does, and takes
/// its connection from <c>--connection</c>.
/// </summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<TrackingStore>
{
    public TrackingStore CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<TrackingStore>()
            .UseNpgsqlTrackingStore("Host=localhost;Database=assetmanager_design")
            .Options);
}
