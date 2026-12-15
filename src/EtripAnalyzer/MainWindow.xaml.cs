using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.Win32;

namespace EtripAnalyzer;

public partial class MainWindow : Window
{
    readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel(new TripDatabase(TripDatabase.DefaultPath));
        DataContext = _vm;
        Loaded += OnLoaded;
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _vm.Load();
            // First start: fill the database from the known export so there is something to look at.
            if (_vm.AllStats.Count == 0 && MainViewModel.FindNewestExport() is { } newest)
                _vm.Import(newest);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not load trips", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import MyPeugeot trip export",
            Filter = "MyPeugeot export (*.myp.json;*.json)|*.myp.json;*.json|All files (*.*)|*.*",
        };
        var dir = Path.GetDirectoryName(MainViewModel.FindNewestExport()) ?? MainViewModel.DownloadsFolder;
        if (dir is not null && Directory.Exists(dir)) dlg.InitialDirectory = dir;
        if (dlg.ShowDialog(this) == true) RunImport(dlg.FileName);
    }

    void ImportDefault_Click(object sender, RoutedEventArgs e)
    {
        if (MainViewModel.FindNewestExport() is not { } newest)
        {
            MessageBox.Show(this, $"No *.myp.json export found in\n{MainViewModel.DownloadsFolder}\nor its subfolders.", "Import", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        RunImport(newest);
    }

    void RunImport(string file)
    {
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            _vm.Import(file);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Import failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Hyperlink { Tag: Trip trip })
        {
            _vm.Reveal(trip);
            if (_vm.SelectedTrip is { } t) TripGrid.ScrollIntoView(t);
        }
    }

    void PeriodGrid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: PeriodRow row })
        {
            _vm.ShowPeriod(row);
            if (TripGrid.Parent is TabItem tab) tab.IsSelected = true;
        }
    }

    void OpenMap_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedTrip?.MapUrl is { Length: > 0 } url)
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    void OpenDbFolder_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_vm.DatabasePath}\"") { UseShellExecute = true });
    }
}
