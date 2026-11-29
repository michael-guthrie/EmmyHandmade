using AssetManager.Core.Data;
using AssetManager.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Core.Tests;

/// <summary>
/// SQLite has no decimal type; EF Core stores decimals as text. These tests run the shared
/// services' decimal sums, products and comparisons on a real SQLite database built by the
/// desktop app's migrations, to prove they translate and return exact values.
/// </summary>
public class SqliteQueryTests
{
    [Fact]
    public async Task Migrations_and_seed_create_a_usable_database()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using var db = store.CreateDbContext();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.True(await db.UnitsOfMeasure.AnyAsync());
        Assert.True(await db.InventoryItems.AnyAsync());

        // Seeding again inserts nothing.
        Assert.Equal(0, await SeedData.EnsureSeededAsync(db));
    }

    [Fact]
    public async Task Quarter_summary_sums_order_totals_and_expenses()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using (var db = store.CreateDbContext()) await TestData.AddScenarioAsync(db);

        var reports = new ExpenseReportService(store, new InventoryCalculationService(store));
        var summary = await reports.GetQuarterSummaryAsync(2026, 1);

        // Order 15.75 + misc 4.20.
        Assert.Equal(19.95M, summary.ExpenseTotal);
        Assert.Equal(30.00M, summary.SalesTotal);
    }

    [Fact]
    public async Task Range_detail_groups_order_figures()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using (var db = store.CreateDbContext()) await TestData.AddScenarioAsync(db);

        var reports = new ExpenseReportService(store, new InventoryCalculationService(store));
        var detail = await reports.GetRangeDetailAsync(new DateTime(2026, 1, 1), new DateTime(2026, 3, 31));

        Assert.Equal(12.50M, detail.Purchases);
        Assert.Equal(3.50M, detail.Shipping);
        Assert.Equal(0.75M, detail.Tax);
        Assert.Equal(1.00M, detail.Discount);
        Assert.Equal(4.20M, detail.Miscellaneous);
        Assert.Equal(30.00M, detail.Sales);
    }

    [Fact]
    public async Task Order_history_projection_computes_totals_in_sql()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using (var db = store.CreateDbContext()) await TestData.AddScenarioAsync(db);

        await using var read = store.CreateDbContext();

        // The same shape as the WPF order history list.
        var totals = await read.Orders.AsNoTracking()
            .OrderByDescending(o => o.DatePlaced)
            .Select(o => (o.Shipping ?? 0M) + (o.Tax ?? 0M)
                         + (o.OrderItems.Sum(oi => (decimal?)(oi.Quantity * oi.UnitPrice)) ?? 0M)
                         - (o.Discount ?? 0M))
            .ToListAsync();

        Assert.Equal(new[] { 15.75M }, totals);
    }

    [Fact]
    public async Task Inventory_totals_net_purchases_against_usage()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        var scenario = await AddScenarioAsync(store);

        var inventory = new InventoryCalculationService(store);
        var total = await inventory.GetTotalAtDateAsync(scenario.Item.Id, new DateTime(2026, 3, 31));

        // 10 bought - 3 used in a batch - 2 sold directly = 5 oz, valued at 1.25.
        Assert.True(total.IsComputable);
        Assert.Equal(5M, total.Quantity);
        Assert.Equal(6.25M, total.Value);
    }

    [Fact]
    public async Task Product_totals_net_production_against_sales()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        var scenario = await AddScenarioAsync(store);

        var inventory = new InventoryCalculationService(store);
        var total = await inventory.GetProductTotalAtDateAsync(scenario.Product.Id, new DateTime(2026, 3, 31));

        Assert.Equal(6M, total.TotalProduced);
        Assert.Equal(4M, total.TotalOut);
        Assert.Equal(2M, total.Remaining);
    }

    [Fact]
    public async Task Batch_line_is_costed_against_purchases()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        var scenario = await AddScenarioAsync(store);

        var costing = new BatchCostingService(store);
        var cost = await costing.CalculateLineCostAsync(
            scenario.Item.Id, 3M, TestData.Ounce, new DateTime(2026, 2, 15));

        Assert.Equal(CostStatus.Costed, cost.Status);
        Assert.Equal(3.75M, cost.Cost);
    }

    [Fact]
    public async Task Decimals_keep_full_precision()
    {
        await using var store = await SqliteTrackingStore.CreateAsync();
        await using (var db = store.CreateDbContext())
        {
            db.MiscellaneousExpenses.Add(new Data.Entities.MiscellaneousExpense
            {
                DateOfExpense = new DateTime(2026, 5, 5),
                Amount = 0.1234M,
                Description = "Precision",
            });
            await db.SaveChangesAsync();
        }

        await using var read = store.CreateDbContext();
        var stored = await read.MiscellaneousExpenses.Where(e => e.Amount > 0.1M).Select(e => e.Amount).SingleAsync();
        Assert.Equal(0.1234M, stored);
    }

    private static async Task<(Data.Entities.InventoryItem Item, Data.Entities.BatchProduct Product)> AddScenarioAsync(
        SqliteTrackingStore store)
    {
        await using var db = store.CreateDbContext();
        return await TestData.AddScenarioAsync(db);
    }
}
