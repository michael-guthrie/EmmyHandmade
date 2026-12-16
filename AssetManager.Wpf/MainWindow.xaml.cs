using System.ComponentModel;
using System.Windows;
using AssetManager.Core.Data.Import;
using AssetManager.Infrastructure;
using AssetManager.ViewModels;
using AssetManager.Views;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Win32;

namespace AssetManager;

/// <summary>
/// The hub window. Child windows are opened through <see cref="WindowManager"/>, which replaced
/// the two generic <c>CommonWindowHandling</c> methods and the hand-kept list of open windows.
/// </summary>
public partial class MainWindow : Window
{
    private readonly WindowManager _windows;
    private readonly DatabaseBackupService _backup;
    private readonly LegacyImportService _legacyImport;
    private readonly QuarterlyExpenseViewModel _quarterlyViewModel;

    public MainWindow(
        WindowManager windows,
        DatabaseBackupService backup,
        LegacyImportService legacyImport,
        QuarterlyExpenseViewModel quarterlyViewModel,
        ExpenseDetailViewModel detailViewModel)
    {
        _windows = windows;
        _backup = backup;
        _legacyImport = legacyImport;
        _quarterlyViewModel = quarterlyViewModel;

        InitializeComponent();

        QuarterlyPanel.DataContext = quarterlyViewModel;
        DetailPanel.DataContext = detailViewModel;

        Loaded += (_, _) => quarterlyViewModel.InitializeBackground();
        Closing += OnClosing;
    }

    #region File menu

    private async void ExportDataMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            AddExtension = true,
            CheckPathExists = true,
            DefaultExt = ".db",
            FileName = _backup.SuggestedFileName,
            Filter = "SQLite database backup (*.db)|*.db",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            OverwritePrompt = true,
        };

        if (dialog.ShowDialog(this) != true) return;

        var previousCursor = Cursor;
        Cursor = System.Windows.Input.Cursors.Wait;
        try
        {
            await _backup.BackupAsync(dialog.FileName);

            MessageBox.Show(this,
                "Backup complete:" + Environment.NewLine + dialog.FileName,
                "Export data", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (BackupFailedException ex)
        {
            MessageBox.Show(this,
                "The backup did not complete." + Environment.NewLine + Environment.NewLine + ex.Message,
                "Export data", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            WeakReferenceMessenger.Default.Send(new Messages.AppError(ex, "Could not export the data."));
        }
        finally
        {
            Cursor = previousCursor;
        }
    }

    private async void ImportLegacyDataMenuItem_Click(object sender, RoutedEventArgs e)
    {
        const string title = "Import data from the old app";

        if (_windows.OpenWindows.Any(w => w != this))
        {
            MessageBox.Show(this, "Close the other windows first, so none of them shows data from before the import.",
                title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var previousCursor = Cursor;
        try
        {
            Cursor = System.Windows.Input.Cursors.Wait;
            var canImport = await _legacyImport.CanImportAsync();
            Cursor = previousCursor;

            if (!canImport)
            {
                MessageBox.Show(this,
                    "This app already has data of its own (orders, batches, products, output, expenses or new " +
                    "inventory items), so the old app's data can't be imported into it." + Environment.NewLine + Environment.NewLine +
                    "The import is for a new installation, before anything has been entered.",
                    title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var likely = _legacyImport.FindLikelyOldDatabase();
            var dialog = new OpenFileDialog
            {
                Title = "Choose the old app's database (AssetManager.mdf)",
                Filter = "Old AssetManager database (*.mdf)|*.mdf",
                CheckFileExists = true,
                InitialDirectory = likely is null ? null : System.IO.Path.GetDirectoryName(likely),
                FileName = likely is null ? string.Empty : System.IO.Path.GetFileName(likely),
            };

            if (dialog.ShowDialog(this) != true) return;

            var confirm = MessageBox.Show(this,
                "Copy all the data from" + Environment.NewLine + dialog.FileName + Environment.NewLine + Environment.NewLine +
                "into this app? The old file is not changed. The starter units and ingredients here are replaced " +
                "by the old app's own, including any edits you made to them.",
                title, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.OK);
            if (confirm != MessageBoxResult.OK) return;

            Cursor = System.Windows.Input.Cursors.Wait;
            var result = await _legacyImport.ImportAsync(dialog.FileName);
            Cursor = previousCursor;

            // Every lookup and total on screen was loaded before the import.
            WeakReferenceMessenger.Default.Send(new Messages.ItemsChanged([]));
            WeakReferenceMessenger.Default.Send(new Messages.ProductsChanged([]));
            _quarterlyViewModel.InitializeBackground();

            var summary = string.Join(Environment.NewLine,
                result.Tables.Where(t => t.Rows > 0).Select(t => $"  {t.Table}: {t.Rows}"));
            var message = $"Imported {result.TotalRows} rows." + Environment.NewLine + summary;
            if (result.Warnings.Count > 0)
            {
                message += Environment.NewLine + Environment.NewLine + "Please note:" + Environment.NewLine +
                           string.Join(Environment.NewLine, result.Warnings.Select(w => "  - " + w));
            }

            MessageBox.Show(this, message, title, MessageBoxButton.OK,
                result.Warnings.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }
        catch (LegacyImportException ex)
        {
            MessageBox.Show(this,
                "Nothing was imported." + Environment.NewLine + Environment.NewLine + ex.Message,
                title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            WeakReferenceMessenger.Default.Send(new Messages.AppError(ex, "Could not import the old data. Nothing was changed."));
        }
        finally
        {
            Cursor = previousCursor;
        }
    }

    private void AppExitMenuItem_Click(object sender, RoutedEventArgs e) => Close();

    #endregion

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_windows.OpenWindows.Count(w => w != this) == 0) return;

        var message = _windows.HasUnsavedChanges
            ? "You have other windows open with outstanding changes. Do you want to close all windows, losing all changes, and exit?"
            : "You have other windows open. Do you want to close all windows and exit?";

        var icon = _windows.HasUnsavedChanges ? MessageBoxImage.Warning : MessageBoxImage.Question;
        var defaultChoice = _windows.HasUnsavedChanges ? MessageBoxResult.Cancel : MessageBoxResult.OK;

        var choice = MessageBox.Show(this, message,
            _windows.HasUnsavedChanges ? "Warning!" : "Confirmation",
            MessageBoxButton.OKCancel, icon, defaultChoice);

        if (choice != MessageBoxResult.OK)
        {
            e.Cancel = true;
            return;
        }

        foreach (var window in _windows.OpenWindows.Where(w => w != this).ToList())
        {
            window.Close();
        }
    }

    #region Navigation

    private void ViewInvButton_Click(object sender, RoutedEventArgs e) =>
        _windows.ShowSingleton<ViewInventory>();

    private void ManageItemsButton_Click(object sender, RoutedEventArgs e) =>
        _windows.ShowSingleton<ManageItems>();

    private void ViewProductsButton_Click(object sender, RoutedEventArgs e) =>
        _windows.ShowSingleton<ViewProducts>();

    private void OrderHistoryButton_Click(object sender, RoutedEventArgs e) =>
        _windows.ShowSingleton<OrderHistory>();

    private void BatchHistoryButton_Click(object sender, RoutedEventArgs e) =>
        _windows.ShowSingleton<BatchHistory>();

    private void OutputHistoryButton_Click(object sender, RoutedEventArgs e) =>
        _windows.ShowSingleton<OutputHistory>();

    private void ManageMiscExpButton_Click(object sender, RoutedEventArgs e) =>
        _windows.ShowSingleton<ManageMiscExpenses>();

    private void AddOrderButton_Click(object sender, RoutedEventArgs e) =>
        _windows.Show<ModifyOrder>(w => w.LoadForNew());

    private void AddBatchButton_Click(object sender, RoutedEventArgs e) =>
        _windows.Show<ModifyBatch>(w => w.LoadForNew());

    private void AddOutputButton_Click(object sender, RoutedEventArgs e) =>
        _windows.Show<ModifyOutput>(w => w.LoadForNew());

    #endregion
}
