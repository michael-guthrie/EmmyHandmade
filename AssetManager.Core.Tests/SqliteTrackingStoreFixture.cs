using AssetManager.Core.Data;
using AssetManager.Core.Data.Entities;
using AssetManager.Migrations.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Core.Tests;

/// <summary>
/// A real SQLite database built by the desktop app's migrations and seeder, held in memory for
/// the life of one test. The shared connection keeps the in-memory database alive between the
/// contexts the services create.
/// </summary>
public sealed class SqliteTrackingStore : IDbContextFactory<TrackingStore>, IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<TrackingStore> _options;

    private SqliteTrackingStore()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<TrackingStore>()
            .UseSqlite(_connection, sqlite =>
                sqlite.MigrationsAssembly(typeof(SqliteTrackingStoreExtensions).Assembly.GetName().Name))
            .Options;
    }

    public static async Task<SqliteTrackingStore> CreateAsync()
    {
        var store = new SqliteTrackingStore();
        await using var db = store.CreateDbContext();
        await db.Database.MigrateAsync();
        await SeedData.EnsureSeededAsync(db);
        return store;
    }

    public TrackingStore CreateDbContext() => new(_options);

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
}

/// <summary>Small, hand-checkable data set used by the service tests.</summary>
public static class TestData
{
    public const int Ounce = 102;

    public static async Task<(InventoryItem Item, BatchProduct Product)> AddScenarioAsync(TrackingStore db)
    {
        var item = new InventoryItem { Name = "Test Oil", UnitOfMeasureId = Ounce };
        var product = new BatchProduct { Name = "Test Soap" };
        db.AddRange(item, product);
        await db.SaveChangesAsync();

        // 10 oz at 1.25 = 12.50, plus 3.50 shipping and 0.75 tax, less 1.00 discount = 15.75.
        db.Orders.Add(new Order
        {
            Source = "Supplier",
            DatePlaced = new DateTime(2026, 1, 10),
            DateReceived = new DateTime(2026, 1, 12),
            Shipping = 3.50M,
            Tax = 0.75M,
            Discount = 1.00M,
            OrderItems = { new OrderItem { InventoryItemId = item.Id, Quantity = 10M, UnitPrice = 1.25M, UnitOfMeasureId = Ounce } },
        });

        db.MiscellaneousExpenses.Add(new MiscellaneousExpense
        {
            DateOfExpense = new DateTime(2026, 2, 1),
            Amount = 4.20M,
            Description = "Labels",
        });

        // 3 oz used in a batch producing 6 bars.
        db.Batches.Add(new Batch
        {
            ProductId = product.Id,
            BatchDate = new DateTime(2026, 2, 15),
            Cost = 3.75M,
            UnitsProduced = 6M,
            BatchItems = { new BatchItem { InventoryItemId = item.Id, Quantity = 3M, UnitOfMeasureId = Ounce } },
        });

        // 2 oz of the raw material and 4 bars sold for 30.00.
        db.OutRecords.Add(new OutRecord
        {
            Date = new DateTime(2026, 3, 1),
            TotalSale = 30.00M,
            Materials = { new OutRecordMaterial { InventoryItemId = item.Id, Quantity = 2M } },
            Products = { new OutRecordProduct { BatchProductId = product.Id, Quantity = 4M } },
        });

        await db.SaveChangesAsync();
        return (item, product);
    }
}
