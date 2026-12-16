using System.Data.Common;
using System.Globalization;
using AssetManager.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AssetManager.Core.Data.Import;

/// <summary>
/// Copies everything from the old app's database (SQL Server LocalDB, built by EF6) into a new,
/// empty database built by the EF Core migrations. Used once, by the desktop app, to bring the
/// old data across to SQLite.
///
/// <para>The old schema differs from the new one in column types (varchar, decimal precision),
/// cascade rules and constraint names, but not in table or column names. So the old database is
/// read with plain <c>SELECT *</c> on each table, rows are matched to the model by column name,
/// and every value goes through the model on the way in. Nothing here depends on SQL Server: the
/// source is any open <see cref="DbConnection"/>, which is what lets the tests use SQLite as a
/// stand-in.</para>
///
/// <para>Ids are kept, so every foreign key still points at the right row. That is only safe in a
/// database holding nothing of the user's own, so the import refuses to run otherwise (see
/// <see cref="HasUserDataAsync"/>). The starter units, conversions and ingredients that the seeder
/// put there are replaced by the old database's copies, which the old app seeded from the same
/// list and the user may since have edited.</para>
///
/// <para>Everything is read before anything is written, and all writes share one transaction, so
/// a failure at any point leaves the new database as it was.</para>
/// </summary>
public static class LegacyDataImporter
{
    /// <summary>
    /// Every entity in the model, parents before children, so foreign keys are satisfied as rows
    /// go in. A test checks this covers the whole model, so a new entity can't be missed.
    /// </summary>
    public static IReadOnlyList<Type> ImportOrder { get; } =
    [
        typeof(UnitOfMeasure),
        typeof(UnitConversion),
        typeof(InventoryItem),
        typeof(BatchProduct),
        typeof(Batch),
        typeof(BatchItem),
        typeof(BatchLossItem),
        typeof(Order),
        typeof(OrderItem),
        typeof(OutRecord),
        typeof(OutRecordMaterial),
        typeof(OutRecordProduct),
        typeof(MiscellaneousExpense),
    ];

    /// <summary>
    /// True when the database holds anything beyond the starter data the seeder adds: any order,
    /// batch, product, output record or expense, or an inventory item that isn't a starter one.
    /// Import is refused in that case, because the old ids would collide with the user's rows.
    /// </summary>
    public static async Task<bool> HasUserDataAsync(TrackingStore db, CancellationToken ct = default)
    {
        if (await db.Orders.AnyAsync(ct) ||
            await db.OrderItems.AnyAsync(ct) ||
            await db.BatchProducts.AnyAsync(ct) ||
            await db.Batches.AnyAsync(ct) ||
            await db.BatchItems.AnyAsync(ct) ||
            await db.BatchLossItems.AnyAsync(ct) ||
            await db.OutRecords.AnyAsync(ct) ||
            await db.OutRecordMaterials.AnyAsync(ct) ||
            await db.OutRecordProducts.AnyAsync(ct) ||
            await db.MiscellaneousExpenses.AnyAsync(ct))
        {
            return true;
        }

        var starterNames = SeedData.StarterInventoryItemNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var itemNames = await db.InventoryItems.AsNoTracking().Select(i => i.Name).ToListAsync(ct);
        return itemNames.Any(name => !starterNames.Contains(name));
    }

    /// <summary>
    /// Reads every table from <paramref name="source"/> and writes the rows into
    /// <paramref name="target"/>, keeping their ids.
    /// </summary>
    /// <param name="source">An open connection to the old app's database. It is only read.</param>
    /// <param name="target">The new database, already migrated. It must hold no user data.</param>
    /// <exception cref="LegacyImportException">
    /// The new database already holds user data, or the source isn't an old AssetManager
    /// database. Nothing has been written.
    /// </exception>
    public static async Task<LegacyImportResult> ImportAsync(
        DbConnection source, TrackingStore target, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        if (await HasUserDataAsync(target, ct))
        {
            throw new LegacyImportException(
                "This database already has data of its own (orders, batches, products, output, " +
                "expenses or new inventory items). Old data can only be imported into a new, empty database.");
        }

        var warnings = new List<string>();

        // 1. Read everything. The old app's data is small (a few thousand rows at most), and
        //    reading first means a bad source can't leave the target half-written.
        var tables = new List<(IEntityType Type, List<object> Rows)>();
        foreach (var clrType in ImportOrder)
        {
            var entityType = target.Model.FindEntityType(clrType)
                ?? throw new InvalidOperationException($"{clrType.Name} is not in the model.");

            var rows = await ReadTableAsync(source, entityType, warnings, ct);
            MakeUniqueNamesUnique(entityType, rows, warnings);
            tables.Add((entityType, rows));
        }

        // 2. Write everything, in one transaction.
        var strategy = target.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await target.Database.BeginTransactionAsync(ct);

            // The starter rows are replaced by the old database's own copies. Children first.
            await target.UnitConversions.ExecuteDeleteAsync(ct);
            await target.InventoryItems.ExecuteDeleteAsync(ct);
            await target.UnitsOfMeasure.ExecuteDeleteAsync(ct);

            foreach (var (_, rows) in tables)
            {
                if (rows.Count == 0) continue;

                target.AddRange(rows);
                await target.SaveChangesAsync(ct);
                target.ChangeTracker.Clear();
            }

            await transaction.CommitAsync(ct);
        });

        return new LegacyImportResult(
            tables.Select(t => new LegacyTableCount(t.Type.GetTableName()!, t.Rows.Count)).ToList(),
            warnings);
    }

    private static async Task<List<object>> ReadTableAsync(
        DbConnection source, IEntityType entityType, List<string> warnings, CancellationToken ct)
    {
        var table = entityType.GetTableName()!;
        var storeObject = StoreObjectIdentifier.Table(table, entityType.GetSchema());
        var properties = entityType.GetProperties().Where(p => p.PropertyInfo is not null).ToList();

        await using var command = source.CreateCommand();

        // Double quotes delimit an identifier in both SQL Server and SQLite, which matters here
        // because "Order" is a reserved word.
        command.CommandText = $"SELECT * FROM \"{table}\"";

        DbDataReader reader;
        try
        {
            reader = await command.ExecuteReaderAsync(ct);
        }
        catch (DbException ex)
        {
            throw new LegacyImportException(
                $"The selected database has no \"{table}\" table, so it doesn't look like one from the old AssetManager app.", ex);
        }

        await using (reader)
        {
            var ordinals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                ordinals[reader.GetName(i)] = i;
            }

            var mapped = new List<(IProperty Property, int Ordinal)>();
            foreach (var property in properties)
            {
                var column = property.GetColumnName(storeObject) ?? property.Name;
                if (ordinals.Remove(column, out var ordinal))
                {
                    mapped.Add((property, ordinal));
                }
                else if (property.IsPrimaryKey() || property.IsForeignKey())
                {
                    throw new LegacyImportException(
                        $"The old \"{table}\" table has no \"{column}\" column, so its rows can't be linked up.");
                }
                else
                {
                    warnings.Add($"The old \"{table}\" table has no \"{column}\" column; it is left empty.");
                }
            }

            foreach (var extra in ordinals.Keys.Order(StringComparer.OrdinalIgnoreCase))
            {
                warnings.Add($"The old \"{table}\" table's \"{extra}\" column has no place in the new database and was not copied.");
            }

            var rows = new List<object>();
            while (await reader.ReadAsync(ct))
            {
                var entity = Activator.CreateInstance(entityType.ClrType)!;
                foreach (var (property, ordinal) in mapped)
                {
                    var value = reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal);
                    property.PropertyInfo!.SetValue(entity, ConvertValue(value, property, table));
                }

                rows.Add(entity);
            }

            return rows;
        }
    }

    private static object? ConvertValue(object? value, IProperty property, string table)
    {
        var targetType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;

        if (value is null)
        {
            if (!property.IsNullable)
            {
                throw new LegacyImportException(
                    $"A row in the old \"{table}\" table has no {property.Name}, which the new database requires.");
            }

            return null;
        }

        if (targetType.IsInstanceOfType(value)) return value;

        try
        {
            return Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            throw new LegacyImportException(
                $"The value \"{value}\" in the old \"{table}\" table's {property.Name} column can't be read as {targetType.Name}.", ex);
        }
    }

    /// <summary>
    /// The new model has unique indexes the old database lacked (product names). Rather than
    /// fail the whole import over a duplicate, the second and later copies get a " (2)", " (3)"
    /// suffix, and a warning says which.
    /// </summary>
    private static void MakeUniqueNamesUnique(IEntityType entityType, List<object> rows, List<string> warnings)
    {
        foreach (var index in entityType.GetIndexes().Where(i => i.IsUnique && i.Properties.Count == 1))
        {
            var property = index.Properties[0];
            if (property.ClrType != typeof(string) || property.PropertyInfo is null) continue;

            var info = property.PropertyInfo;
            var taken = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                if (info.GetValue(row) is not string name) continue;
                if (taken.Add(name)) continue;

                var suffix = 2;
                string renamed;
                do { renamed = $"{name} ({suffix++})"; } while (!taken.Add(renamed));

                info.SetValue(row, renamed);
                warnings.Add($"Two entries in the old \"{entityType.GetTableName()}\" table were both named \"{name}\"; the second is now \"{renamed}\".");
            }
        }
    }
}

/// <summary>How many rows were copied from one table.</summary>
public sealed record LegacyTableCount(string Table, int Rows);

/// <summary>What an import copied, and anything the user should know about it.</summary>
public sealed record LegacyImportResult(IReadOnlyList<LegacyTableCount> Tables, IReadOnlyList<string> Warnings)
{
    public int TotalRows => Tables.Sum(t => t.Rows);
}

/// <summary>An import that was refused or could not read the old data. Nothing was written.</summary>
public sealed class LegacyImportException : Exception
{
    public LegacyImportException(string message, Exception? inner = null) : base(message, inner) { }
}
