# AssetManager — .NET 10 port notes

Two front ends, one copy of the business logic, and one migrations project per database provider.

```
AssetManager.sln
├── AssetManager.Core/                net10.0          entities, DbContext, all business logic
├── AssetManager.Core.Tests/          net10.0          service tests on a real SQLite database
├── AssetManager.Migrations.Sqlite/   net10.0          EF Core migrations for the desktop app
├── AssetManager.Migrations.Npgsql/   net10.0          EF Core migrations for the web app
├── AssetManager.Wpf/                 net10.0-windows  WPF desktop app      → SQLite
└── AssetManager.Blazor/              net10.0          Blazor web app       → PostgreSQL
```

> All projects build clean with the .NET 10 SDK, and CI builds and tests them on every push and
> pull request. Building is not the same as running: the WPF app has not been launched from this
> branch yet. See *Building and testing*.


---

## The two apps keep separate data, on purpose

The desktop app is a standalone local app; the web app is a separate service. They share the
model and every line of business logic in `AssetManager.Core`, but not a database.

| | Desktop (WPF) | Web (Blazor) |
|---|---|---|
| Database | SQLite, one file per Windows user | PostgreSQL |
| Where | `%LOCALAPPDATA%\AssetManager\AssetManager.db` | Server named in `appsettings.json` |
| Install | Nothing beyond the app; no LocalDB, no service | A PostgreSQL server |
| Migrations | `AssetManager.Migrations.Sqlite` | `AssetManager.Migrations.Npgsql` |
| Backup | SQLite online backup to a `.db` file | `pg_dump` |

The web app is planned to become multi-user: one `AssetManagerUser` database mapping Google and
Microsoft sign-ins to a separate `AssetManager_{key}` database per account. That is not built yet.

EF Core migrations are specific to one provider, which is why each provider has its own
migrations project. Use the `UseSqliteTrackingStore` / `UseNpgsqlTrackingStore` extensions from
those projects rather than a bare `UseSqlite` / `UseNpgsql`, so EF Core finds the right set.

### Adding a migration

Change the model in `AssetManager.Core`, then add the migration to **both** projects:

```bash
dotnet ef migrations add <Name> -p AssetManager.Migrations.Sqlite -s AssetManager.Migrations.Sqlite
dotnet ef migrations add <Name> -p AssetManager.Migrations.Npgsql -s AssetManager.Migrations.Npgsql
```

Each project has a design-time factory, so neither app has to be started.

The desktop app applies its migrations at startup. The web app does not yet, so create or update
its database by hand:

```bash
dotnet ef database update -p AssetManager.Migrations.Npgsql -s AssetManager.Migrations.Npgsql \
  --connection "Host=localhost;Database=assetmanager;Username=assetmanager;Password=..."
```

## What changed in the WPF app

| Area | Before | Now |
|---|---|---|
| Framework | .NET Framework 4.7.1 | .NET 10 (`net10.0-windows`) |
| Project | old-style csproj + packages.config | SDK-style csproj |
| ORM | EF6 | EF Core 10 (via Core) |
| Database | SQL Server LocalDB (installed as a prerequisite) | SQLite file in %LOCALAPPDATA%, nothing to install |
| MVVM | MvvmLight 5.2 | CommunityToolkit.Mvvm |
| Behaviors | System.Windows.Interactivity | Microsoft.Xaml.Behaviors.Wpf |
| Animated GIF | WpfAnimatedGif 1.4.13 | WpfAnimatedGif 2.x |
| Service location | CommonServiceLocator | Microsoft.Extensions.DependencyInjection |
| Settings | `Properties.Settings` + App.config | `appsettings.json` + a JSON file in %APPDATA% |
| Config | connection string built in code | `appsettings.json` |

### Why MvvmLight had to go

It is not a preference. [MvvmLightLibs on NuGet](https://www.nuget.org/packages/MvvmLightLibs) is
formally marked deprecated, was last published in September 2018, and targets .NET Framework 3.5
at newest. The maintainer's own note reads: *"MVVM Light is not maintained anymore. I recommend
looking at the CommunityToolkit MVVM package."* `System.Windows.Interactivity`, which it depends
on, is .NET Framework only.

CommunityToolkit.Mvvm maps onto it almost one for one, so the view models kept their shape:

| MvvmLight | CommunityToolkit |
|---|---|
| `ViewModelBase` | `ObservableObject` |
| `RaisePropertyChanged(nameof(X))` | `[ObservableProperty]` source generator |
| `RelayCommand` | `[RelayCommand]` source generator |
| `Messenger.Default` + enum tokens | `WeakReferenceMessenger` + message types |
| `Cleanup()` | `IDisposable` |

The messenger tokens became types in `Infrastructure/Messages.cs`, so the compiler now checks that
a sender and a listener agree — a mistyped enum token used to mean a message that silently went
nowhere. Registrations are weak, so closing a window stops it listening with no explicit cleanup.

### EF6 could have stayed, for the record

EF 6.5.2 (April 2026) added .NET 10 compatibility, and this model is code-first so the
EDMX-designer limitation does not apply. Moving to EF Core was your call to share one data layer
with the web app, not a forced migration.

---

## Running the desktop app

```bash
dotnet build AssetManager.Port.slnf
dotnet run --project AssetManager.Wpf
```

Connection string and startup behaviour live in `AssetManager.Wpf/appsettings.json`:

```json
{
  "ConnectionStrings": { "TrackingStore": "Data Source=%LOCALAPPDATA%\\AssetManager\\AssetManager.db" },
  "Database": { "MigrateOnStartup": true, "SeedOnStartup": true }
}
```

Environment variables in the path are expanded and the folder is created at startup, so the first
launch on a new machine creates the database file, applies the migrations and seeds the starter
data with nothing installed beforehand. A relative path is taken relative to the app's folder. Any
setting can be overridden with an environment variable prefixed `ASSETMANAGER_`.

The file is an ordinary SQLite database: any SQLite tool on the same machine can open it.

### Data from the old app

The old app kept its data in SQL Server LocalDB, in `Data\AssetManager.mdf` beside its program
files (ClickOnce put those under `%LOCALAPPDATA%\Apps\2.0`). **File ▸ Import data from the old
app...** copies all of it into the SQLite file, once:

1. It only runs while the new database holds nothing of the user's own (no orders, batches,
   products, output, expenses or new inventory items), because it keeps the old ids so every
   link between rows survives.
2. It suggests the newest `AssetManager.mdf` it finds and lets you pick another.
3. The old file is never changed. Attaching an `.mdf` to a newer SQL Server upgrades it in place,
   so a file LocalDB doesn't already have attached is copied to a temp folder and the copy is
   read, then detached and deleted.
4. Every table is read first, then everything is written in one transaction, so a failure leaves
   the new database as it was.
5. The starter units, conversions and ingredients are replaced by the old database's own copies
   (the old app seeded the same list, and you may have edited them since); anything missing is
   seeded again afterwards.

It needs LocalDB, which the old app needed too. The work is done by `LegacyDataImporter` in
`AssetManager.Core` (provider-neutral: it reads any `DbConnection`) and `LegacyImportService` in
the WPF app (LocalDB, copying, attaching).

Why not just point EF Core at the old database: the EF Core model does **not** match the schema
EF6 built. EF6 used `varchar` for five name and order columns, `decimal(18,2)` for several money
and quantity columns, cascade deletes on three foreign keys, and its own constraint names
(`PK_dbo.Batch`, `FK_dbo.BatchItem_dbo.Batch_BatchId`, `IX_BatchId`). Table and column names are
the same, though, so the importer reads each table with `SELECT *` and matches columns by name. A
column missing on either side, or a duplicate product name (the new model makes them unique), is
reported in the import's summary rather than failing it.

About the `.mdf` files in the repo: `Data/TrackingStore.mdf` is an empty database with no tables.
`Data/TrackingStoreDesignTime.mdf` holds the full old schema with the starter data (13 units, 31
conversions, 25 ingredients), the same set `SeedData` adds. An opt-in test reads it from a real
SQL Server; see *Building and testing*.

---

## Seeding changed, and it affects the Blazor app too

Reference data (units, conversions, the 25 starter inventory items) used to be seeded through EF
Core's `HasData`, which bakes the rows into the model so migrations insert them. That is wrong
here for two reasons: your SQL Server database already contains this data, and two apps sharing a
model should not both be asserting ownership of the same rows.

`SeedData.EnsureSeededAsync` now runs at startup instead, and is **idempotent and additive**:
units and conversions matched on id, inventory items matched on name, nothing ever updated or
deleted. This mirrors what EF6's `Seed` method actually did with `AddOrUpdate`. An item you have
since renamed or re-costed is left alone.

The `InitialCreate` migrations in both migrations projects contain no seed rows. Keep it that way:
a migration with `InsertData` for these rows would fight the seeder.

---

## Behaviour preserved, and behaviour deliberately changed

### Changed on purpose

**Batch line costing now draws down the remaining need by what each lot actually supplied.** In
`BatchCostingService.CalculateLineCost`, each purchase lot credited value for the amount drawn but
reduced the outstanding need by the *full* lot quantity. Where a lot was partly consumed by
earlier batches, the line stopped costing early and the batch came out cheaper than it was. It now
subtracts the amount drawn, so the shortfall is taken from the next lot.

**Batch costing only uses stock received on or before the batch date.** Prior consumption was
already filtered to earlier batches, but the lots it costed against included orders received
*after* the batch. Lots are now filtered to `DateReceived <= BatchDate`, the same rule inventory
valuation uses. A batch that could not have been made from the stock on hand now shows
"Not found" (incomplete) instead of borrowing a later delivery's price.

**Both of these change batch costs relative to the old desktop app.** The stored `Batch.Cost` is
only recalculated when a batch is opened and saved, so existing records keep their old figure
until then. Both are covered by `AssetManager.Core.Tests` (`dotnet test AssetManager.Core.Tests`).

**Product cost-per-unit now matches the rest of the app.** The old `ViewProducts` screen summed
every batch's cost and divided by every batch's units — a lifetime average. It now uses the shared
service, which walks batches in date order and values what remains against the most recent
production. That is what the old inventory valuation already did, and what the Blazor app shows.
**Expect the Cost Per column to differ from the old app** where a product's cost changed over
time. The old screen was the odd one out.

**The Units column in item history now shows something.** `InventoryItemHistoryViewModel` exposed
`UnitOfMeasureName` as a private property while the XAML bound to it, so that column was always
blank. It is public now.

**A missing intermediate unit conversion no longer crashes.** The EF6 code called `.Single()` when
resolving the alternate-unit bridge, which threw if the row was missing. It reports "Conversion
Error" instead, like the other no-route cases.

**The "New" button on the order window opens Manage Items.** The old `CreateItem` dialog
duplicated the same fields and validation that Manage Items already had. One screen now, and the
lookups refresh automatically when it saves.

**`GridPaginator` was not ported.** It cast every DataGrid row to `List<object>`, which no grid in
this app ever held, so it could not have run without throwing. `InventoryPaginator` — the one the
print command actually used — is ported, with text measured through WPF's `FormattedText` instead
of `System.Drawing`, which drops a Windows-only package used solely to measure strings.

**Window sizes moved to `%APPDATA%\AssetManager\settings.json`.** Previously-remembered sizes are
not carried over; each window reverts to its default once and is then remembered again.

---

## File ▸ Export data

The SQL Server version ran `BACKUP DATABASE`. The desktop app now uses SQLite's online backup,
which copies the live database into a new `.db` file and stays consistent even if a write happens
during the copy. The copy is written to a `.partial` file first and moved into place only when it
is complete, so a failed export never leaves a file that looks like a good backup. Choosing the
app's own data file as the destination is refused.

To restore, close the app and copy the backup over `AssetManager.db`.

The Blazor app's equivalent is `pg_dump`, on its own `/backup` page.

---

## Building and testing

```
dotnet build AssetManager.Port.slnf
dotnet test AssetManager.Port.slnf
```

`AssetManager.Port.slnf` is a solution filter holding the new projects. It leaves out the legacy
`EmmyHandmadeExpense` (.NET Framework 4.7.1, packages.config), which `dotnet build` cannot build.
Opening `AssetManager.sln` in Visual Studio still shows everything.

The WPF project targets `net10.0-windows`, so it builds on Windows. On Linux or macOS, add
`-p:EnableWindowsTargeting=true` to compile it (it will not run there).

`.github/workflows/build.yml` runs the same restore, Release build and tests on `windows-latest` for
every push to `main` and every pull request.

`AssetManager.Core.Tests` builds a real SQLite database from the desktop migrations and runs the
shared services against it: quarter and range expense reports, the order-history totals, inventory
and product totals, and batch line costing. SQLite has no decimal type, so EF Core stores decimals
as text and evaluates sums, products and comparisons with its own SQL functions (`ef_sum`,
`ef_multiply`, `ef_compare`). The tests confirm those return exact values.

The old-data import is tested against an in-memory SQLite copy of the old EF6 schema (every row,
id and value carried across; refusal when the new database has data; rollback when a write fails;
duplicate names; missing columns). One more test reads the real old schema from SQL Server and is
skipped unless `ASSETMANAGER_TEST_LEGACY_SQLSERVER` holds a connection string to an attached copy
of `AssetManager.Wpf/Data/TrackingStoreDesignTime.mdf`, for example on Windows:

```
copy AssetManager.Wpf\Data\TrackingStoreDesignTime*.* %TEMP%
set ASSETMANAGER_TEST_LEGACY_SQLSERVER=Data Source=(localdb)\MSSQLLocalDB;AttachDbFilename=%TEMP%\TrackingStoreDesignTime.mdf;Initial Catalog=LegacyImportTest;Integrated Security=True
dotnet test AssetManager.Port.slnf --filter "FullyQualifiedName~SQL_Server"
```

Attach a copy, not the repo file: attaching upgrades the file to the running SQL Server version.

Reading `Database.ProviderName` inside `ConfigureConventions` works in EF Core 10: the PostgreSQL
migration maps every `DateTime` to `timestamp without time zone`, as intended.

Still unverified, because a build cannot show them: the import's LocalDB steps (finding,
copying, attaching and detaching the old file), which need Windows; XAML bindings (WPF binding errors are runtime
warnings in the Output window, not build errors), nullable warnings at runtime, and the
`WpfAnimatedGif` 2.x XAML namespace in `StartupSplash.xaml`.

---

## Ported file map

| WPF original | Now |
|---|---|
| `Data/*.cs` (13 entities) | `AssetManager.Core/Data/Entities/` |
| `Data/TrackingStore.cs` | `AssetManager.Core/Data/TrackingStore.cs` |
| `Migrations/Configuration.cs` (seed) | `AssetManager.Core/Data/SeedData.cs` |
| `Helpers/InventoryCalculationHelper.cs` | `AssetManager.Core/Services/InventoryCalculationService.cs` |
| costing inline in `BatchViewModelBase` | `AssetManager.Core/Services/BatchCostingService.cs` |
| conversion cascade, inline ×6 | `AssetManager.Core/Services/UnitConversionService.cs` |
| `ItemLookup` / `ProductLookup` / `UnitLookup` | `Infrastructure/LookupCache.cs` |
| `Helpers/MessengerToken.cs` | `Infrastructure/Messages.cs` |
| `Properties/Settings` | `Infrastructure/UserSettingsService.cs` |
| `MainWindow.CommonWindowHandling` | `Infrastructure/WindowManager.cs` |
| `MainWindow.ExportDataMenuItem_Click` | `Infrastructure/DatabaseBackupService.cs` (SQLite backup) |
| `Migrations/*` (EF6) | `AssetManager.Migrations.Sqlite/` and `AssetManager.Migrations.Npgsql/` (fresh `InitialCreate`) |
| LocalDB connection setup | `Infrastructure/DesktopDatabase.cs` |
| `Add*/Edit*ViewModel` pairs | one view model each, with a nullable id |
| `Helpers/GridPaginator.cs` | not ported (see above) |
| `Views/CreateItem.xaml` | not ported (see above) |
