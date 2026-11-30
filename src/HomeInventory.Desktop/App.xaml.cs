using System.IO;
using System.Windows;
using System.Windows.Threading;
using HomeInventory.Desktop.Data;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Desktop.Views;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Desktop;

public partial class App : System.Windows.Application
{
    private ApiHostService? _api_host;
    private TrayIconService? _tray_icon;
    private MainWindow? _main_window;
    private bool _balloon_shown;
    private bool _is_exiting;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        StartupWindow? startup_window = null;

        try
        {
            startup_window = new StartupWindow();
            startup_window.Show();

            var database = await InventoryDatabase.InitializeAsync();
            var session = new SessionService(database, new Pbkdf2PasswordHasher());
            startup_window.Close();
            startup_window = null;
            var login_window = new LoginWindow(session);
            if (login_window.ShowDialog() != true)
            {
                Shutdown(0);
                return;
            }

            var inventory_service = new InventoryService(database, session);
            var theme_service = new ThemeService();
            var preferences = await inventory_service.GetPreferencesAsync();
            if (preferences.IsSuccess)
            {
                theme_service.Apply(preferences.Value!.Theme == HomeInventory.Domain.Users.ThemeMode.Dark);
            }

            var view_model = new MainViewModel(
                inventory_service,
                new DialogService(session, inventory_service, theme_service),
                theme_service);

            var window = new MainWindow(view_model);
            _main_window = window;
            MainWindow = window;
            window.HiddenToTray += OnHiddenToTray;
            window.Show();

            _api_host = new ApiHostService(database);
            try
            {
                await _api_host.StartAsync(ApiHostOptions.FromEnvironment());
                view_model.SetServerStatus($"Servidor local activo en el puerto {_api_host.Port}.");
            }
            catch (Exception exception)
            {
                LogException("ApiHost", exception);
                view_model.SetServerStatus("Servidor local: no disponible.");
                MessageBox.Show(
                    $"No se pudo iniciar el servidor local.\n\n{exception.Message}\n\n" +
                    "La aplicación de escritorio sigue funcionando, pero el celular no podrá conectarse.",
                    "Inventario del Hogar",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            try
            {
                _tray_icon = new TrayIconService(ShowMainWindow, ExitApplication);
                if (!_api_host.IsRunning)
                {
                    _tray_icon.ShowBalloon(
                        "Servidor local no disponible",
                        "Revisa crash.log o el puerto configurado en HOMEINVENTORY_API_PORT.");
                }
            }
            catch (Exception exception)
            {
                // Sin bandeja no hay forma de recuperar la ventana: se cierra
                // normalmente en lugar de quedar oculta en segundo plano.
                LogException("TrayIcon", exception);
                window.HideOnClose = false;
                ShutdownMode = ShutdownMode.OnMainWindowClose;
            }
        }
        catch (Exception exception)
        {
            startup_window?.Close();
            LogException("Startup", exception);
            MessageBox.Show(
                $"No se pudo iniciar la aplicación.\n\n{exception.Message}\n\nRevisa crash.log para más detalles.",
                "Inventario del Hogar",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray_icon?.Dispose();
        _tray_icon = null;

        if (_api_host is not null)
        {
            try
            {
                _api_host.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                LogException("ApiHostStop", exception);
            }

            _api_host = null;
        }

        base.OnExit(e);
    }

    private void ShowMainWindow()
    {
        if (_main_window is null)
        {
            return;
        }

        if (!_main_window.Dispatcher.CheckAccess())
        {
            _main_window.Dispatcher.Invoke(ShowMainWindow);
            return;
        }

        _main_window.ShowFromTray();
    }

    private void OnHiddenToTray(object? sender, EventArgs e)
    {
        if (_balloon_shown || _tray_icon is null)
        {
            return;
        }

        _balloon_shown = true;
        _tray_icon.ShowBalloon(
            "Inventario del Hogar",
            "La aplicación sigue en la bandeja y el servidor local continúa activo.");
    }

    private async void ExitApplication()
    {
        if (_is_exiting)
        {
            return;
        }

        _is_exiting = true;
        _tray_icon?.Dispose();
        _tray_icon = null;
        _main_window?.AllowClose();

        if (_api_host is not null)
        {
            try
            {
                await _api_host.DisposeAsync();
            }
            catch (Exception exception)
            {
                LogException("ApiHostStop", exception);
            }

            _api_host = null;
        }

        Shutdown(0);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogException("DispatcherUnhandledException", e.Exception);
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            LogException("AppDomainUnhandledException", ex);
        }
    }

    private static void LogException(string source, Exception ex)
    {
        try
        {
            var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
            File.AppendAllText(logPath, $"[{DateTime.UtcNow:O}] [{source}] {ex}\n\n");
        }
        catch
        {
        }
    }
}
