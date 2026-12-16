using AssetManager.Core.Data;
using AssetManager.Core.Data.Entities;
using AssetManager.Core.Data.Import;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Core.Tests;

/// <summary>
/// The one-time import of the old app's data. The target is a real SQLite database built by the
/// desktop migrations and seeded, exactly as the app has it on first launch; the source is an
/// in-memory SQLite copy of the old EF6 schema (see <see cref="LegacyDatabase"/>).
/// </summary>
public class LegacyDataImporterTests
{
    [Fact]
    public async Task Import_copies_every_row_and_keeps_ids_and_values()
    {
        using var legacy = LegacyDatabase.WithSampleData();
        await using var store = await SqliteTrackingStore.CreateAsync();

        await using (var db = store.CreateDbContext())
        {
            var result = await LegacyDataImporter.ImportAsync(legacy.Connection, db);

            Assert.Equal(5, Count(result, "UnitOfMeasure"));
            Assert.Equal(2, Count(result, "UnitConversion"));
            Assert.Equal(4, Count(result, "InventoryItem"));
            Assert.Equal(2, Count(result, "Order"));
            Assert.Equal(2, Count(result, "OrderItem"));
            Assert.Equal(1, Count(result, "MiscellaneousExpense"));
            Assert.Equal(25, result.TotalRows);
            Assert.Empty(result.Warnings);
        }

        await using var check = store.CreateDbContext();

        var coconut = await check.InventoryItems.SingleAsync(i => i.Id == 20);
        Assert.Equal("Coconut Oil", coconut.Name);
        Assert.Equal(123.1277420000M, coconut.AlternateUnitOfMeasureFactor);
        Assert.Equal(103, coconut.AlternateUnitOfMeasureId);
        Assert.True(coconut.IsPercentBatchOil);

        var order = await check.Orders.Include(o => o.OrderItems).SingleAsync(o => o.Id == 8);
        Assert.Equal("BB-1001", order.OrderNumber);
        Assert.Equal(1.2345M, order.Tax);
        Assert.Equal(8.99M, order.Shipping);
        Assert.Equal(2.5M, order.Discount);
        Assert.Equal(new DateTime(2016, 1, 25, 14, 30, 0), order.DatePlaced);
        Assert.Equal(new DateTime(2016, 1, 29), order.DateReceived);
        var line = Assert.Single(order.OrderItems);
        Assert.Equal((60, 2, 0.3125M, 128M), (line.Id, line.InventoryItemId, line.UnitPrice, line.Quantity));

        var openOrder = await check.Orders.SingleAsync(o => o.Id == 9);
        Assert.Null(openOrder.DateReceived);
        Assert.Null(openOrder.Tax);

        var batch = await check.Batches
            .Include(b => b.Product).Include(b => b.BatchItems).Include(b => b.BatchLossItems)
            .SingleAsync(b => b.Id == 11);
        Assert.Equal("Lavender Soap", batch.Product!.Name);
        Assert.Equal(12.75M, batch.Cost);
        Assert.Equal(24M, batch.UnitsProduced);
        Assert.Contains(batch.BatchItems, bi => bi.Id == 40 && bi.Quantity == 30.12345678M);
        Assert.Equal(1.5M, Assert.Single(batch.BatchLossItems).Quantity);

        var sale = await check.OutRecords.Include(o => o.Materials).Include(o => o.Products).SingleAsync(o => o.Id == 17);
        Assert.Equal(96M, sale.TotalSale);
        Assert.Equal((22, 6M), (Assert.Single(sale.Materials).InventoryItemId, sale.Materials.Single().Quantity));
        Assert.Equal((3, 12M), (Assert.Single(sale.Products).BatchProductId, sale.Products.Single().Quantity));

        var expense = await check.MiscellaneousExpenses.SingleAsync();
        Assert.Equal((4, 35M, "Market stall fee"), (expense.Id, expense.Amount, expense.Description));
    }

    [Fact]
    public async Task Import_replaces_the_starter_rows_with_the_old_databases_copies()
    {
        using var legacy = LegacyDatabase.WithSampleData();
        await using var store = await SqliteTrackingStore.CreateAsync();

        await using (var db = store.CreateDbContext())
        {
            Assert.Equal(25, await db.InventoryItems.CountAsync());
            await LegacyDataImporter.ImportAsync(legacy.Connection, db);
        }

        await using var check = store.CreateDbContext();

        // Exactly the old database's units, items and conversions, under the old ids.
        Assert.Equal([102, 103, 104, 105, 114], await check.UnitsOfMeasure.Select(u => u.Id).OrderBy(id => id).ToListAsync());
        Assert.Equal([2, 20, 22, 31], await check.InventoryItems.Select(i => i.Id).OrderBy(id => id).ToListAsync());
        Assert.Equal(2, await check.UnitConversions.CountAsync());
    }

    [Fact]
    public async Task Seeding_after_an_import_only_tops_up_missing_starter_data()
    {
        using var legacy = LegacyDatabase.WithSampleData();
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();
        await LegacyDataImporter.ImportAsync(legacy.Connection, db);

        // Startup runs the seeder every launch. It must not touch the imported rows.
        await SeedData.EnsureSeededAsync(db);

        Assert.Equal("Peppermint Essential Oil", (await db.InventoryItems.SingleAsync(i => i.Id == 31)).Name);
        Assert.Single(await db.InventoryItems.Where(i => i.Name == "Coconut Oil").ToListAsync());
        Assert.Equal(25 + 1, await db.InventoryItems.CountAsync());
    }

    [Fact]
    public async Task An_empty_old_database_imports_nothing_and_leaves_no_starter_data_behind()
    {
        using var legacy = LegacyDatabase.Empty();
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();

        var result = await LegacyDataImporter.ImportAsync(legacy.Connection, db);

        Assert.Equal(0, result.TotalRows);
        Assert.False(await db.InventoryItems.AnyAsync());

        // The next startup's seeding puts the starter data back.
        await SeedData.EnsureSeededAsync(db);
        Assert.Equal(25, await db.InventoryItems.CountAsync());
    }

    [Fact]
    public async Task Import_is_refused_when_the_new_database_has_data_of_its_own()
    {
        using var legacy = LegacyDatabase.WithSampleData();
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();

        db.MiscellaneousExpenses.Add(new MiscellaneousExpense { DateOfExpense = new DateTime(2026, 12, 1), Amount = 5M, Description = "Tape" });
        await db.SaveChangesAsync();

        Assert.True(await LegacyDataImporter.HasUserDataAsync(db));
        await Assert.ThrowsAsync<LegacyImportException>(() => LegacyDataImporter.ImportAsync(legacy.Connection, db));
        Assert.Equal("Tape", (await db.MiscellaneousExpenses.SingleAsync()).Description);
        Assert.Equal(25, await db.InventoryItems.CountAsync());
    }

    [Fact]
    public async Task A_new_inventory_item_counts_as_user_data_but_the_starter_items_do_not()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();

        Assert.False(await LegacyDataImporter.HasUserDataAsync(db));

        db.InventoryItems.Add(new InventoryItem { Name = "Goat Milk", UnitOfMeasureId = 102 });
        await db.SaveChangesAsync();

        Assert.True(await LegacyDataImporter.HasUserDataAsync(db));
    }

    [Fact]
    public async Task A_database_that_is_not_from_the_old_app_is_rejected_without_changes()
    {
        using var unrelated = LegacyDatabase.Unrelated();
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();

        var ex = await Assert.ThrowsAsync<LegacyImportException>(() => LegacyDataImporter.ImportAsync(unrelated.Connection, db));

        Assert.Contains("UnitOfMeasure", ex.Message);
        Assert.Equal(25, await db.InventoryItems.CountAsync());
    }

    [Fact]
    public async Task A_failed_write_rolls_back_everything()
    {
        using var legacy = LegacyDatabase.WithSampleData();

        // An order line pointing at an item that doesn't exist: the foreign key fails part way
        // through the writes, after the starter rows have been deleted and units inserted.
        legacy.Execute("""INSERT INTO "OrderItem" VALUES (62, 9, 999, '1.0', '1.0', 102);""");

        await using var store = await SqliteTrackingStore.CreateAsync();
        await using (var db = store.CreateDbContext())
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => LegacyDataImporter.ImportAsync(legacy.Connection, db));
        }

        await using var check = store.CreateDbContext();
        Assert.Equal(25, await check.InventoryItems.CountAsync());
        Assert.Equal(13, await check.UnitsOfMeasure.CountAsync());
        Assert.False(await check.Orders.AnyAsync());
        Assert.False(await LegacyDataImporter.HasUserDataAsync(check));
    }

    [Fact]
    public async Task Duplicate_product_names_are_renamed_with_a_warning()
    {
        using var legacy = LegacyDatabase.WithSampleData();

        // The old database had no unique index on product names; the new one does.
        legacy.Execute("""INSERT INTO "BatchProduct" VALUES (8, 'Lavender Soap');""");

        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();

        var result = await LegacyDataImporter.ImportAsync(legacy.Connection, db);

        Assert.Equal("Lavender Soap (2)", (await db.BatchProducts.SingleAsync(p => p.Id == 8)).Name);
        Assert.Equal("Lavender Soap", (await db.BatchProducts.SingleAsync(p => p.Id == 3)).Name);
        Assert.Contains(result.Warnings, w => w.Contains("Lavender Soap (2)"));
    }

    [Fact]
    public async Task A_missing_or_extra_old_column_is_reported_not_fatal()
    {
        using var legacy = LegacyDatabase.WithSampleData();
        legacy.Execute("""ALTER TABLE "Order" DROP COLUMN "Discount";""");
        legacy.Execute("""ALTER TABLE "Order" ADD COLUMN "Notes" TEXT NULL;""");

        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();

        var result = await LegacyDataImporter.ImportAsync(legacy.Connection, db);

        Assert.Null((await db.Orders.SingleAsync(o => o.Id == 8)).Discount);
        Assert.Contains(result.Warnings, w => w.Contains("\"Discount\""));
        Assert.Contains(result.Warnings, w => w.Contains("\"Notes\""));
    }

    [Fact]
    public async Task Import_order_covers_the_whole_model_with_parents_first()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();

        var order = LegacyDataImporter.ImportOrder;
        var modelTypes = db.Model.GetEntityTypes().Select(e => e.ClrType).ToHashSet();
        Assert.Equal(modelTypes.OrderBy(t => t.Name), order.OrderBy(t => t.Name));

        foreach (var entityType in db.Model.GetEntityTypes())
        {
            foreach (var fk in entityType.GetForeignKeys())
            {
                Assert.True(
                    order.ToList().IndexOf(fk.PrincipalEntityType.ClrType) < order.ToList().IndexOf(entityType.ClrType),
                    $"{fk.PrincipalEntityType.ClrType.Name} must be imported before {entityType.ClrType.Name}.");
            }
        }
    }

    /// <summary>
    /// The real thing: reads an old database on SQL Server. Runs only when
    /// <c>ASSETMANAGER_TEST_LEGACY_SQLSERVER</c> holds a connection string to a copy of
    /// <c>AssetManager.Wpf/Data/TrackingStoreDesignTime.mdf</c> (the old schema with its starter
    /// data), for example LocalDB with <c>AttachDbFilename</c>, or a SQL Server container.
    /// </summary>
    [LegacySqlServerFact]
    public async Task Import_reads_the_old_schema_from_SQL_Server()
    {
        await using var source = new SqlConnection(LegacySqlServerFactAttribute.ConnectionString);
        await source.OpenAsync();

        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();

        var result = await LegacyDataImporter.ImportAsync(source, db);

        Assert.Empty(result.Warnings);
        Assert.Equal(13, Count(result, "UnitOfMeasure"));
        Assert.Equal(31, Count(result, "UnitConversion"));
        Assert.Equal(25, Count(result, "InventoryItem"));

        var coconut = await db.InventoryItems.SingleAsync(i => i.Name == "Coconut Oil");
        Assert.Equal(123.1277420000M, coconut.AlternateUnitOfMeasureFactor);
        Assert.Equal(0.02957353M, (await db.UnitConversions.SingleAsync(c => c.UnitFromId == 101 && c.UnitToId == 111)).Factor);

        // The starter data the old app seeded is the same set the new seeder adds.
        Assert.Equal(0, await SeedData.EnsureSeededAsync(db));
    }

    private static int Count(LegacyImportResult result, string table) =>
        result.Tables.Single(t => t.Table == table).Rows;
}

/// <summary>Skips the test unless a legacy SQL Server database is configured.</summary>
public sealed class LegacySqlServerFactAttribute : FactAttribute
{
    public static string? ConnectionString =>
        Environment.GetEnvironmentVariable("ASSETMANAGER_TEST_LEGACY_SQLSERVER");

    public LegacySqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            Skip = "Set ASSETMANAGER_TEST_LEGACY_SQLSERVER to a copy of the old database to run this.";
        }
    }
}
