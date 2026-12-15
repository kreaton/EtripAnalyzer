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
        Title = $"Etrip Analyzer {BuildInfo.Version}";
        Loaded += OnLoaded;
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _vm.Load();
            // A file passed on the command line ("Open with", or dropped on the exe) is imported straight away.
            foreach (var arg in Environment.GetCommandLineArgs().Skip(1))
                if (File.Exists(arg)) RunImport(arg);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not load trips", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    void About_Click(object sender, RoutedEventArgs e) => new AboutWindow(_vm.DatabasePath) { Owner = this }.ShowDialog();

    void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import MyPeugeot trip export",
            Filter = "MyPeugeot export (*.myp;*.myp.json;*.json)|*.myp;*.myp.json;*.json|All files (*.*)|*.*",
        };
        // Start where the last export came from; any folder can be picked.
        var dir = Path.GetDirectoryName(_vm.LastImportFile);
        if (dir is not null && Directory.Exists(dir)) dlg.InitialDirectory = dir;
        if (dlg.ShowDialog(this) == true) RunImport(dlg.FileName);
    }

    void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            foreach (var f in files) RunImport(f);
    }

    void ReimportLast_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.LastImportFile is not { } last) return;
        if (!File.Exists(last))
        {
            MessageBox.Show(this, $"The last imported file is no longer there:\n{last}\n\nUse Import to pick the export.", "Re-import", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        RunImport(last);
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
