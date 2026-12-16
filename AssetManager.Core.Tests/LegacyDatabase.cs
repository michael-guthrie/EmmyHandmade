using Microsoft.Data.Sqlite;

namespace AssetManager.Core.Tests;

/// <summary>
/// A stand-in for the old app's SQL Server database, in in-memory SQLite. The tables and columns
/// are exactly the ones EF6 built (checked against the TrackingStoreDesignTime.mdf in the repo,
/// including the EF6 <c>__MigrationHistory</c> table). Decimals and dates are stored as text, the
/// way they come back from SQL Server once formatted, so the importer's type conversion is
/// exercised too.
/// </summary>
public sealed class LegacyDatabase : IDisposable
{
    private const string Schema = """
        CREATE TABLE "__MigrationHistory" ("MigrationId" TEXT NOT NULL, "ContextKey" TEXT NOT NULL, "Model" BLOB NOT NULL, "ProductVersion" TEXT NOT NULL);
        CREATE TABLE "UnitOfMeasure" ("Id" INTEGER NOT NULL PRIMARY KEY, "Name" TEXT NOT NULL, "UnitType" INTEGER NOT NULL);
        CREATE TABLE "UnitConversion" ("UnitFromId" INTEGER NOT NULL, "UnitToId" INTEGER NOT NULL, "Factor" TEXT NOT NULL, PRIMARY KEY ("UnitFromId", "UnitToId"));
        CREATE TABLE "InventoryItem" ("Id" INTEGER NOT NULL PRIMARY KEY, "Name" TEXT NOT NULL, "UnitOfMeasureId" INTEGER NOT NULL, "AlternateUnitOfMeasureFactor" TEXT NULL, "AlternateUnitOfMeasureId" INTEGER NULL, "IsPercentBatchOil" INTEGER NOT NULL);
        CREATE TABLE "BatchProduct" ("Id" INTEGER NOT NULL PRIMARY KEY, "Name" TEXT NOT NULL);
        CREATE TABLE "Batch" ("Id" INTEGER NOT NULL PRIMARY KEY, "BatchDate" TEXT NOT NULL, "Description" TEXT NULL, "Cost" TEXT NULL, "UnitsProduced" TEXT NULL, "ProductId" INTEGER NOT NULL);
        CREATE TABLE "BatchItem" ("Id" INTEGER NOT NULL PRIMARY KEY, "BatchId" INTEGER NOT NULL, "InventoryItemId" INTEGER NOT NULL, "Quantity" TEXT NOT NULL, "UnitOfMeasureId" INTEGER NOT NULL);
        CREATE TABLE "BatchLossItem" ("Id" INTEGER NOT NULL PRIMARY KEY, "BatchId" INTEGER NOT NULL, "InventoryItemId" INTEGER NOT NULL, "Quantity" TEXT NOT NULL, "UnitOfMeasureId" INTEGER NOT NULL);
        CREATE TABLE "Order" ("Id" INTEGER NOT NULL PRIMARY KEY, "Source" TEXT NULL, "OrderNumber" TEXT NULL, "Link" TEXT NULL, "Tax" TEXT NULL, "Shipping" TEXT NULL, "DatePlaced" TEXT NOT NULL, "DateReceived" TEXT NULL, "Discount" TEXT NULL);
        CREATE TABLE "OrderItem" ("Id" INTEGER NOT NULL PRIMARY KEY, "OrderId" INTEGER NOT NULL, "InventoryItemId" INTEGER NOT NULL, "UnitPrice" TEXT NOT NULL, "Quantity" TEXT NOT NULL, "UnitOfMeasureId" INTEGER NOT NULL);
        CREATE TABLE "OutRecord" ("Id" INTEGER NOT NULL PRIMARY KEY, "Date" TEXT NOT NULL, "Description" TEXT NULL, "TotalSale" TEXT NOT NULL);
        CREATE TABLE "OutRecordMaterial" ("OutRecordId" INTEGER NOT NULL, "InventoryItemId" INTEGER NOT NULL, "Quantity" TEXT NOT NULL, PRIMARY KEY ("OutRecordId", "InventoryItemId"));
        CREATE TABLE "OutRecordProduct" ("OutRecordId" INTEGER NOT NULL, "Quantity" TEXT NOT NULL, "BatchProductId" INTEGER NOT NULL, PRIMARY KEY ("OutRecordId", "BatchProductId"));
        CREATE TABLE "MiscellaneousExpense" ("Id" INTEGER NOT NULL PRIMARY KEY, "DateOfExpense" TEXT NOT NULL, "Amount" TEXT NOT NULL, "Description" TEXT NOT NULL);
        """;

    /// <summary>
    /// A small business history. Ids deliberately don't start at 1 and have gaps, as they would
    /// after deletes, so the test proves ids are kept rather than renumbered.
    /// </summary>
    private const string SampleData = """
        INSERT INTO "__MigrationHistory" VALUES ('201601212124450_AddBatchProduct', 'AssetManager.Migrations.Configuration', x'00', '6.1.3-40302');
        INSERT INTO "UnitOfMeasure" VALUES (102, 'oz', 2), (103, 'gal', 1), (104, 'lb', 2), (105, 'ea', 0), (114, 'drop', 1);
        INSERT INTO "UnitConversion" VALUES (104, 102, '16.00000000'), (102, 104, '.06250000');
        INSERT INTO "InventoryItem" VALUES
            (2, 'Olive Oil', 102, NULL, NULL, 1),
            (20, 'Coconut Oil', 102, '123.1277420000', 103, 1),
            (22, 'Gift Box 4x4x4', 105, NULL, NULL, 0),
            (31, 'Peppermint Essential Oil', 114, NULL, NULL, 0);
        INSERT INTO "BatchProduct" VALUES (3, 'Lavender Soap'), (7, 'Peppermint Lip Balm');
        INSERT INTO "Batch" VALUES (11, '2016-02-03 00:00:00.000', 'First lavender batch', '12.75', '24.00', 3);
        INSERT INTO "BatchItem" VALUES (40, 11, 2, '30.12345678', 102), (41, 11, 20, '0.25000000', 103);
        INSERT INTO "BatchLossItem" VALUES (5, 11, 2, '1.50000000', 102);
        INSERT INTO "Order" VALUES
            (8, 'Bramble Berry', 'BB-1001', 'https://example.com/orders/1001', '1.2345', '8.9900', '2016-01-25 14:30:00.000', '2016-01-29 00:00:00.000', '2.50000000'),
            (9, NULL, NULL, NULL, NULL, NULL, '2016-03-01 09:00:00.000', NULL, NULL);
        INSERT INTO "OrderItem" VALUES (60, 8, 2, '0.312500', '128.000000', 102), (61, 9, 31, '4.990000', '1.000000', 114);
        INSERT INTO "OutRecord" VALUES (17, '2016-02-20 00:00:00.000', 'Farmers market', '96.00');
        INSERT INTO "OutRecordMaterial" VALUES (17, 22, '6.00');
        INSERT INTO "OutRecordProduct" VALUES (17, '12.00', 3);
        INSERT INTO "MiscellaneousExpense" VALUES (4, '2016-02-01 00:00:00.000', '35.00000000', 'Market stall fee');
        """;

    public SqliteConnection Connection { get; }

    private LegacyDatabase(bool withSchema, bool withData)
    {
        Connection = new SqliteConnection("Data Source=:memory:");
        Connection.Open();
        if (withSchema) Execute(Schema);
        if (withData) Execute(SampleData);
    }

    /// <summary>The old schema with the sample history in it.</summary>
    public static LegacyDatabase WithSampleData() => new(withSchema: true, withData: true);

    /// <summary>The old schema, no rows.</summary>
    public static LegacyDatabase Empty() => new(withSchema: true, withData: false);

    /// <summary>A database with none of the old tables in it.</summary>
    public static LegacyDatabase Unrelated() => new(withSchema: false, withData: false);

    public void Execute(string sql)
    {
        using var command = Connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public void Dispose() => Connection.Dispose();
}
