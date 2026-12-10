using System.Diagnostics;
using System.Windows;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;

namespace HomeInventory.Desktop.Views;

/// <summary>Visor del registro local de errores (T-12.02).</summary>
public partial class ErrorLogWindow : Window
{
    public ErrorLogWindow(ErrorLogViewModel view_model)
    {
        ArgumentNullException.ThrowIfNull(view_model);
        InitializeComponent();
        ViewModel = view_model;
        DataContext = view_model;
    }

    public ErrorLogViewModel ViewModel { get; }

    public static ErrorLogWindow Create() =>
        new(new ErrorLogViewModel(
            AppLog.LogsDirectory,
            logs_directory => ErrorLogReader.ReadRecent(logs_directory),
            Clipboard.SetText,
            OpenFolder));

    private static void OpenFolder(string folder)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            AppLog.Error("ErrorLogWindow", exception);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => ViewModel.Refresh();
}
