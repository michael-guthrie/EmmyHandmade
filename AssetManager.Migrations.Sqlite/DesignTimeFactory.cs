using AssetManager.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AssetManager.Migrations.Sqlite;

/// <summary>
/// Lets <c>dotnet ef</c> build a SQLite <see cref="TrackingStore"/> without starting the WPF app,
/// which cannot run on a build machine. The connection is only used by commands that touch a real
/// database, such as <c>dotnet ef database update</c>.
/// </summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<TrackingStore>
{
    public TrackingStore CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<TrackingStore>()
            .UseSqliteTrackingStore("Data Source=design-time.db")
            .Options);
}
