using AssetManager.Core.Data;
using AssetManager.Core.Data.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Core.Tests;

/// <summary>
/// A private in-memory SQLite database per test, plus small builders for the rows costing needs.
/// The connection stays open for the life of the object, which is what keeps the database alive.
/// </summary>
internal sealed class TestDatabase : IDbContextFactory<TrackingStore>, IDisposable
{
    public const int Ounce = 1;
    public const int Pound = 2;
    public const int Each = 3;

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<TrackingStore> _options;
    private int _productId;

    public TestDatabase()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<TrackingStore>().UseSqlite(_connection).Options;

        using var db = CreateDbContext();
        db.Database.EnsureCreated();

        db.UnitsOfMeasure.AddRange(
            new UnitOfMeasure { Id = Ounce, Name = "oz", UnitType = 2 },
            new UnitOfMeasure { Id = Pound, Name = "lb", UnitType = 2 },
            new UnitOfMeasure { Id = Each, Name = "each", UnitType = 0 });
        db.UnitConversions.Add(new UnitConversion { UnitFromId = Pound, UnitToId = Ounce, Factor = 16M });

        var product = new BatchProduct { Name = "Test soap" };
        db.BatchProducts.Add(product);
        db.SaveChanges();
        _productId = product.Id;
    }

    public TrackingStore CreateDbContext() => new(_options);

    public InventoryItem AddItem(string name = "Olive oil", int unit = Ounce, bool isOil = false)
    {
        using var db = CreateDbContext();
        var item = new InventoryItem { Name = name, UnitOfMeasureId = unit, IsPercentBatchOil = isOil };
        db.InventoryItems.Add(item);
        db.SaveChanges();
        return item;
    }

    /// <summary>Adds a single-line order. Pass a null <paramref name="received"/> for one still in transit.</summary>
    public OrderItem AddLot(InventoryItem item, decimal quantity, decimal unitPrice, DateTime? received, int? unit = null)
    {
        using var db = CreateDbContext();
        var order = new Order { DatePlaced = (received ?? new DateTime(2020, 1, 1)).AddDays(-7), DateReceived = received };
        var line = new OrderItem
        {
            InventoryItemId = item.Id,
            Quantity = quantity,
            UnitPrice = unitPrice,
            UnitOfMeasureId = unit ?? item.UnitOfMeasureId,
        };
        order.OrderItems.Add(line);
        db.Orders.Add(order);
        db.SaveChanges();
        return line;
    }

    /// <summary>Records an earlier batch that used and/or lost some of an item.</summary>
    public Batch AddBatch(DateTime date, InventoryItem item, decimal used, decimal lost = 0M, int? unit = null)
    {
        using var db = CreateDbContext();
        var batch = new Batch { ProductId = _productId, BatchDate = date };
        if (used != 0M)
            batch.BatchItems.Add(new BatchItem { InventoryItemId = item.Id, Quantity = used, UnitOfMeasureId = unit ?? item.UnitOfMeasureId });
        if (lost != 0M)
            batch.BatchLossItems.Add(new BatchLossItem { InventoryItemId = item.Id, Quantity = lost, UnitOfMeasureId = unit ?? item.UnitOfMeasureId });
        db.Batches.Add(batch);
        db.SaveChanges();
        return batch;
    }

    public void Dispose() => _connection.Dispose();
}
