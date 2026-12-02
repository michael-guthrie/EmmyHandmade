using AssetManager.Core.Services;
using static AssetManager.Core.Tests.TestDatabase;

namespace AssetManager.Core.Tests;

public sealed class BatchCostingServiceTests : IDisposable
{
    private static readonly DateTime Jan1 = new(2024, 1, 1);
    private static readonly DateTime Feb1 = new(2024, 2, 1);
    private static readonly DateTime Mar1 = new(2024, 3, 1);
    private static readonly DateTime Apr1 = new(2024, 4, 1);

    private readonly TestDatabase _db = new();
    private readonly BatchCostingService _service;

    public BatchCostingServiceTests() => _service = new BatchCostingService(_db);

    public void Dispose() => _db.Dispose();

    private Task<BatchLineCost> Cost(int itemId, decimal qty, DateTime? date, int unit = Ounce) =>
        _service.CalculateLineCostAsync(itemId, qty, unit, date);

    // ---- Guard cases -------------------------------------------------------------------------

    [Fact]
    public async Task No_batch_date_is_not_costed()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);

        var result = await Cost(item.Id, 5M, null);

        Assert.Equal(CostStatus.NoBatchDate, result.Status);
        Assert.Null(result.Cost);
    }

    [Fact]
    public async Task Zero_quantity_costs_zero()
    {
        var item = _db.AddItem();

        var result = await Cost(item.Id, 0M, Mar1);

        Assert.Equal(CostStatus.Zero, result.Status);
        Assert.Equal(0M, result.Cost);
    }

    [Fact]
    public async Task Unknown_item_reports_no_item_selected()
    {
        var result = await Cost(999, 5M, Mar1);

        Assert.Equal(CostStatus.NoItemSelected, result.Status);
    }

    [Fact]
    public async Task Unit_with_no_conversion_route_is_a_conversion_error()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);

        var result = await Cost(item.Id, 5M, Mar1, unit: Each);

        Assert.Equal(CostStatus.ConversionError, result.Status);
        Assert.Null(result.Cost);
    }

    [Fact]
    public async Task Not_enough_stock_is_not_found()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);

        var result = await Cost(item.Id, 11M, Mar1);

        Assert.Equal(CostStatus.NotFound, result.Status);
        Assert.Null(result.Cost);
    }

    // ---- Lot selection -----------------------------------------------------------------------

    [Fact]
    public async Task Line_within_one_lot_costs_at_that_lots_price()
    {
        var item = _db.AddItem();
        var lot = _db.AddLot(item, 10M, 1.50M, Jan1);

        var result = await Cost(item.Id, 4M, Mar1);

        Assert.Equal(CostStatus.Costed, result.Status);
        Assert.Equal(6.00M, result.Cost);
        var entry = Assert.Single(result.History);
        Assert.Equal(lot.Id, entry.OrderItem.Id);
        Assert.Equal(4M, entry.AdjustedQuantity);
    }

    [Fact]
    public async Task Line_spanning_two_lots_costs_oldest_first()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);
        _db.AddLot(item, 10M, 2M, Feb1);

        var result = await Cost(item.Id, 15M, Mar1);

        Assert.Equal(CostStatus.Costed, result.Status);
        Assert.Equal(10M * 1M + 5M * 2M, result.Cost);
        Assert.Equal(new[] { 10M, 5M }, result.History.Select(h => h.AdjustedQuantity));
    }

    [Fact]
    public async Task Lots_received_on_the_same_day_are_drawn_in_id_order()
    {
        var item = _db.AddItem();
        var first = _db.AddLot(item, 10M, 1M, Jan1);
        _db.AddLot(item, 10M, 2M, Jan1);

        var result = await Cost(item.Id, 10M, Mar1);

        Assert.Equal(10M, result.Cost);
        Assert.Equal(first.Id, Assert.Single(result.History).OrderItem.Id);
    }

    [Fact]
    public async Task Lot_bought_in_another_unit_is_converted()
    {
        // Bought by the pound at $16/lb; the item is tracked and used in ounces, so $1/oz.
        var item = _db.AddItem(unit: Ounce);
        _db.AddLot(item, 2M, 16M, Jan1, unit: Pound);

        var result = await Cost(item.Id, 20M, Mar1);

        Assert.Equal(CostStatus.Costed, result.Status);
        Assert.Equal(20M, result.Cost);
    }

    [Fact]
    public async Task Line_entered_in_another_unit_is_converted()
    {
        var item = _db.AddItem(unit: Ounce);
        _db.AddLot(item, 32M, 1M, Jan1);

        var result = await Cost(item.Id, 1M, Mar1, unit: Pound);

        Assert.Equal(16M, result.Cost);
    }

    [Fact]
    public async Task Orders_not_yet_received_are_ignored()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, received: null);

        var result = await Cost(item.Id, 5M, Mar1);

        Assert.Equal(CostStatus.NotFound, result.Status);
    }

    // ---- Prior consumption -------------------------------------------------------------------

    [Fact]
    public async Task Lot_used_up_by_earlier_batches_is_skipped()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);
        _db.AddLot(item, 10M, 2M, Jan1.AddDays(1));
        _db.AddBatch(Feb1, item, used: 10M);

        var result = await Cost(item.Id, 5M, Mar1);

        Assert.Equal(10M, result.Cost);
    }

    [Fact]
    public async Task Earlier_losses_count_as_consumption()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);
        _db.AddLot(item, 10M, 2M, Jan1.AddDays(1));
        _db.AddBatch(Feb1, item, used: 6M, lost: 4M);

        var result = await Cost(item.Id, 5M, Mar1);

        Assert.Equal(10M, result.Cost);
    }

    [Fact]
    public async Task Batches_on_the_same_day_or_later_do_not_consume_ahead()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);
        _db.AddLot(item, 10M, 2M, Jan1.AddDays(1));
        _db.AddBatch(Mar1, item, used: 10M);
        _db.AddBatch(Apr1, item, used: 10M);

        var result = await Cost(item.Id, 5M, Mar1);

        Assert.Equal(5M, result.Cost);
    }

    [Fact]
    public async Task Prior_consumption_in_another_unit_is_converted()
    {
        var item = _db.AddItem(unit: Ounce);
        _db.AddLot(item, 16M, 1M, Jan1);
        _db.AddLot(item, 16M, 2M, Jan1.AddDays(1));
        _db.AddBatch(Feb1, item, used: 1M, unit: Pound);

        var result = await Cost(item.Id, 4M, Mar1);

        Assert.Equal(8M, result.Cost);
    }

    // ---- Partly used lots and the batch date ----------------------------------------------------

    [Fact]
    public async Task Partly_used_lot_supplies_only_what_is_left_then_the_next_lot()
    {
        // Lot 1 has 6 left after an earlier batch used 4. Costing 8 takes those 6 at $1 and 2
        // more from lot 2 at $2. (Previously the need was reduced by lot 1's full 10, so the
        // line stopped after lot 1 and came out at $6.)
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);
        _db.AddLot(item, 10M, 2M, Jan1.AddDays(1));
        _db.AddBatch(Feb1, item, used: 4M);

        var result = await Cost(item.Id, 8M, Mar1);

        Assert.Equal(CostStatus.Costed, result.Status);
        Assert.Equal(6M * 1M + 2M * 2M, result.Cost);
        Assert.Equal(new[] { 6M, 2M }, result.History.Select(h => h.AdjustedQuantity));
    }

    [Fact]
    public async Task Partly_used_lot_that_covers_the_line_is_the_only_one_drawn()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);
        _db.AddLot(item, 10M, 2M, Jan1.AddDays(1));
        _db.AddBatch(Feb1, item, used: 4M);

        var result = await Cost(item.Id, 6M, Mar1);

        Assert.Equal(6M, result.Cost);
        Assert.Single(result.History);
    }

    [Fact]
    public async Task Partly_used_lot_in_another_unit_is_drawn_down_correctly()
    {
        // 1 lb (16 oz) at $16/lb = $1/oz, 4 oz already used; then 1 lb at $32/lb = $2/oz.
        // Costing 14 oz: 12 oz at $1 + 2 oz at $2.
        var item = _db.AddItem(unit: Ounce);
        _db.AddLot(item, 1M, 16M, Jan1, unit: Pound);
        _db.AddLot(item, 1M, 32M, Jan1.AddDays(1), unit: Pound);
        _db.AddBatch(Feb1, item, used: 4M);

        var result = await Cost(item.Id, 14M, Mar1);

        Assert.Equal(12M + 4M, result.Cost);
    }

    [Fact]
    public async Task Lot_received_after_the_batch_is_not_used()
    {
        // Only 5 were on hand on the batch date, so the batch cannot be fully costed from stock.
        // (Previously the April lot was drawn on anyway.)
        var item = _db.AddItem();
        _db.AddLot(item, 5M, 1M, Jan1);
        _db.AddLot(item, 10M, 3M, Apr1);

        var result = await Cost(item.Id, 8M, Mar1);

        Assert.Equal(CostStatus.NotFound, result.Status);
        Assert.Null(result.Cost);
    }

    [Fact]
    public async Task Later_lot_does_not_affect_a_line_earlier_stock_covers()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 1M, Jan1);
        _db.AddLot(item, 10M, 3M, Apr1);

        var result = await Cost(item.Id, 8M, Mar1);

        Assert.Equal(8M, result.Cost);
    }

    [Fact]
    public async Task Lot_received_on_the_batch_date_is_used()
    {
        var item = _db.AddItem();
        _db.AddLot(item, 10M, 2M, Mar1);

        var result = await Cost(item.Id, 5M, Mar1);

        Assert.Equal(CostStatus.Costed, result.Status);
        Assert.Equal(10M, result.Cost);
    }

    // ---- Whole-batch costing -------------------------------------------------------------------

    [Fact]
    public async Task Costing_many_lines_matches_costing_each_alone()
    {
        var oil = _db.AddItem("Olive oil");
        var lye = _db.AddItem("Lye");
        _db.AddLot(oil, 10M, 1M, Jan1);
        _db.AddLot(oil, 10M, 2M, Feb1);
        _db.AddLot(lye, 5M, 4M, Jan1);

        var lines = new[]
        {
            new BatchLineInput(1, oil.Id, 15M, Ounce),
            new BatchLineInput(2, lye.Id, 2M, Ounce),
            new BatchLineInput(3, oil.Id, 0M, Ounce),
            new BatchLineInput(4, 999, 1M, Ounce),
        };

        var results = await _service.CalculateLineCostsAsync(lines, Mar1);

        Assert.Equal((await Cost(oil.Id, 15M, Mar1)).Cost, results[1].Cost);
        Assert.Equal(8M, results[2].Cost);
        Assert.Equal(CostStatus.Zero, results[3].Status);
        Assert.Equal(CostStatus.NoItemSelected, results[4].Status);
    }

    [Fact]
    public async Task Costing_many_lines_without_a_date_reports_every_line()
    {
        var item = _db.AddItem();
        var lines = new[] { new BatchLineInput(1, item.Id, 1M, Ounce), new BatchLineInput(2, item.Id, 2M, Ounce) };

        var results = await _service.CalculateLineCostsAsync(lines, null);

        Assert.All(results.Values, r => Assert.Equal(CostStatus.NoBatchDate, r.Status));
        Assert.Equal(2, results.Count);
    }

    // ---- Percentages ---------------------------------------------------------------------------

    [Fact]
    public async Task Percentages_are_a_share_of_the_batch_when_there_are_no_oils()
    {
        var a = _db.AddItem("A");
        var b = _db.AddItem("B");

        var result = await _service.CalculateUsedItemPercentagesAsync(new[]
        {
            new BatchLineInput(1, a.Id, 30M, Ounce),
            new BatchLineInput(2, b.Id, 10M, Ounce),
        });

        Assert.Equal(75M, result[1]);
        Assert.Equal(25M, result[2]);
    }

    [Fact]
    public async Task Percentages_are_against_oil_weight_when_any_oil_is_present()
    {
        var oil = _db.AddItem("Coconut oil", isOil: true);
        var lye = _db.AddItem("Lye");

        var result = await _service.CalculateUsedItemPercentagesAsync(new[]
        {
            new BatchLineInput(1, oil.Id, 20M, Ounce),
            new BatchLineInput(2, lye.Id, 3M, Ounce),
        });

        Assert.Equal(100M, result[1]);
        Assert.Equal(15M, result[2]);
    }

    [Fact]
    public async Task Percentages_are_blank_when_lines_use_different_units()
    {
        var a = _db.AddItem("A");
        var b = _db.AddItem("B");

        var result = await _service.CalculateUsedItemPercentagesAsync(new[]
        {
            new BatchLineInput(1, a.Id, 30M, Ounce),
            new BatchLineInput(2, b.Id, 1M, Pound),
        });

        Assert.All(result.Values, Assert.Null);
    }

    // ---- Summary -------------------------------------------------------------------------------

    [Fact]
    public void Summary_totals_usage_and_loss_and_divides_by_units()
    {
        var used = new[] { new BatchLineCost(CostStatus.Costed, 10M, []), BatchLineCost.ZeroCost() };
        var lost = new[] { new BatchLineCost(CostStatus.Costed, 2M, []) };

        var summary = BatchCostingService.Summarise(used, lost, unitsProduced: 4M);

        Assert.Equal(12M, summary.TotalCost);
        Assert.Equal(3M, summary.PerUnitCost);
        Assert.True(summary.IsComplete);
    }

    [Fact]
    public void Summary_is_incomplete_when_a_line_could_not_be_costed()
    {
        var used = new[] { new BatchLineCost(CostStatus.Costed, 10M, []), BatchLineCost.None(CostStatus.NotFound) };

        var summary = BatchCostingService.Summarise(used, [], unitsProduced: 0M);

        Assert.Equal(10M, summary.TotalCost);
        Assert.False(summary.IsComplete);
        Assert.Null(summary.PerUnitCost);
        Assert.Equal("10.00 (incomplete)", summary.TotalCostDisplay);
    }

    [Fact]
    public void Summary_has_no_total_when_there_are_no_lines()
    {
        var summary = BatchCostingService.Summarise([], [], unitsProduced: 1M);

        Assert.Null(summary.TotalCost);
        Assert.True(summary.IsComplete);
    }
}
