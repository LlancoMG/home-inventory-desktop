using System.IO;
using System.Windows;
using System.Windows.Threading;
using HomeInventory.Application.Assistant;
using HomeInventory.Desktop.Data;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Desktop.Views;
using HomeInventory.Infrastructure.Assistant;
using HomeInventory.Infrastructure.Backup;
using HomeInventory.Infrastructure.Cloud;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Desktop;

public partial class App : System.Windows.Application
{
    private AlertEvaluationService? _alert_evaluation;
    private BackupScheduler? _backup_scheduler;
    private AssistantHostService? _assistant_host;
    private MainViewModel? _main_view_model;
    private TrayIconService? _tray_icon;
    private MainWindow? _main_window;
    private bool _balloon_shown;
    private bool _assistant_error_shown;
    private bool _is_exiting;

    private static readonly TimeSpan shutdown_timeout = TimeSpan.FromSeconds(10);

    private readonly UnhandledErrorPolicy _error_policy = new();

    public App()
    {
        ConfigureLog();
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private static void ConfigureLog()
    {
        try
        {
            AppLog.Configure(AppLog.ResolveLogsDirectory(DesktopPaths.ResolveDataDirectory()));
            AppLog.Information("App", $"Inicio de la versión {AppVersionInfo.Current}.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Sin carpeta de registros la app funciona igual; solo no deja rastro.
        }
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

            await AppRestart.WaitForPreviousInstanceAsync(e.Args);
            var database = await OpenDatabaseAsync();
            if (database is null)
            {
                startup_window.Close();
                Shutdown(0);
                return;
            }

            var session = new SessionService(database, new Pbkdf2PasswordHasher());
            startup_window.Close();
            startup_window = null;
            var security = new SecurityService(database);
            if (SecurityService.DescribeRestore(database.Restore) is { } restore_message)
            {
                MessageBox.Show(
                    restore_message,
                    "Inventario del Hogar",
                    MessageBoxButton.OK,
                    database.Restore.Status == RestoreStatus.Restored
                        ? MessageBoxImage.Information
                        : MessageBoxImage.Warning);
            }

            if (SecurityService.DescribeKeyRotation(database.KeyRotation) is { } rotation_message)
            {
                MessageBox.Show(
                    rotation_message,
                    "Inventario del Hogar",
                    MessageBoxButton.OK,
                    database.KeyRotation.Status == KeyRotationStatus.Rotated
                        ? MessageBoxImage.Information
                        : MessageBoxImage.Warning);
            }

            var households = new HouseholdSwitchService(database, session);
            var login_window = new LoginWindow(session, households);
            login_window.ContentRendered += (_, _) => AppWindowIcon.Apply(login_window);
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

            // En modo nube los ajustes del asistente viven en la base compartida y
            // el bot corre en el servidor; la PC solo los edita (T-15.03). Cada hogar
            // tiene su propio bot: solo se ven y se editan los del hogar abierto (T-15.04).
            var cloud_settings = database.Cloud?.CreateSettingsStore().ForHousehold(database.HouseholdId);
            var assistant_directory = database.AssistantDirectory;
            IAssistantSecretStore assistant_secrets = cloud_settings is null
                ? new DpapiAssistantSecretStore(assistant_directory)
                : new CloudAssistantSecretStore(cloud_settings);
            var assistant_access = new AssistantAccessService(cloud_settings is null
                ? new JsonAssistantAccessStore(assistant_directory)
                : new CloudAssistantAccessStore(cloud_settings));
            var assistant_pairing = new AssistantPairingService();
            if (cloud_settings is not null)
            {
                var pairing_store = new CloudAssistantPairingStore(cloud_settings);
                assistant_pairing.CodeChanged += (_, _) => PublishPairingCode(pairing_store, assistant_pairing.Export());
            }
            var assistant_settings = new AssistantSettingsService(
                assistant_secrets,
                assistant_access,
                assistant_pairing);
            _assistant_host = new AssistantHostService(
                database,
                assistant_secrets,
                assistant_access,
                assistant_pairing,
                new AssistantRateLimiter(),
                new FileAssistantAuditLog(assistant_directory),
                session_user_id: session.UserId,
                runs_remotely: database.IsCloud);

            var view_model = new MainViewModel(
                inventory_service,
                new DialogService(
                    session,
                    inventory_service,
                    theme_service,
                    assistant_settings,
                    _assistant_host,
                    security)
                {
                    DataLocation = new DataLocationService(database),
                    Households = households
                },
                theme_service);
            _main_view_model = view_model;

            var window = new MainWindow(view_model);
            _main_window = window;
            MainWindow = window;
            window.HiddenToTray += OnHiddenToTray;
            window.ChooseOnClose = () =>
            {
                var choice_window = new CloseChoiceWindow { Owner = window };
                return choice_window.ShowDialog() == true ? choice_window.Choice : CloseChoice.Cancel;
            };
            window.LogoutRequested += (_, _) => ExitApplication(restart: true);
            window.ExitRequested += (_, _) => ExitApplication();
            AppRestart.OrderlyRestart = () => ExitApplication(restart: true);
            window.ContentRendered += (_, _) => AppWindowIcon.Apply(window);
            window.Show();

            // En la nube el servidor evalúa las alertas y respalda la base; si la PC
            // también lo hiciera, duplicaría trabajo y competiría por los mismos avisos.
            if (!database.IsCloud)
            {
                _alert_evaluation = AlertEvaluationService.Create(
                    database,
                    exception => LogException("AlertEvaluation", exception));
                _alert_evaluation.Start();

                _backup_scheduler = BackupScheduler.Create(
                    security.Backups,
                    exception => LogException("Backup", exception));
                _backup_scheduler.Start();
            }

            try
            {
                _tray_icon = new TrayIconService(ShowMainWindow, () => ExitApplication());
            }
            catch (Exception exception)
            {
                // Sin bandeja no hay forma de recuperar la ventana: se cierra
                // normalmente en lugar de quedar oculta en segundo plano.
                LogException("TrayIcon", exception);
                window.HideOnClose = false;
                ShutdownMode = ShutdownMode.OnMainWindowClose;
            }

            _assistant_host.StatusChanged += OnAssistantStatusChanged;
            UpdateAssistantStatus();
            try
            {
                await _assistant_host.StartAsync();
            }
            catch (Exception exception)
            {
                LogException("AssistantHost", exception);
            }

            UpdateAssistantStatus();
        }
        catch (Exception exception)
        {
            startup_window?.Close();
            LogException("Startup", exception);
            MessageBox.Show(
                UnhandledErrorPolicy.BuildStartupMessage(exception, AppLog.LogsDirectory),
                "Inventario del Hogar",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>
    /// Abre los datos. Si la nube está elegida y no responde, el usuario decide:
    /// reintentar, abrir la copia local solo en esta sesión o salir.
    /// </summary>
    private static async Task<InventoryDatabase?> OpenDatabaseAsync()
    {
        var force_local = false;
        while (true)
        {
            try
            {
                return await InventoryDatabase.InitializeAsync(force_local: force_local);
            }
            catch (CloudUnavailableException exception)
            {
                AppLog.Information("App", "La base en la nube no respondió al iniciar.");
                var answer = MessageBox.Show(
                    $"{exception.Message}\n\nSí: reintentar.\nNo: abrir la copia de esta PC solo por esta vez (puede estar desactualizada y lo que cambies no pasa a la nube).\nCancelar: salir.",
                    "Inventario del Hogar · Nube no disponible",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning);
                if (answer == MessageBoxResult.Cancel)
                {
                    return null;
                }

                force_local = answer == MessageBoxResult.No;
            }
        }
    }

    private static async void PublishPairingCode(CloudAssistantPairingStore store, AssistantPairingSnapshot? snapshot)
    {
        try
        {
            await store.PublishAsync(snapshot);
        }
        catch (Exception exception)
        {
            LogException("AssistantPairingPublish", exception);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray_icon?.Dispose();
        _tray_icon = null;

        if (_assistant_host is not null)
        {
            _assistant_host.StatusChanged -= OnAssistantStatusChanged;
            _main_view_model = null;
            try
            {
                RunOffUiThread(_assistant_host.DisposeAsync);
            }
            catch (Exception exception)
            {
                LogException("AssistantHostStop", exception);
            }

            _assistant_host = null;
        }

        if (_alert_evaluation is not null)
        {
            try
            {
                RunOffUiThread(_alert_evaluation.DisposeAsync);
            }
            catch (Exception exception)
            {
                LogException("AlertEvaluationStop", exception);
            }

            _alert_evaluation = null;
        }

        StopBackupScheduler();
        base.OnExit(e);
        AppLog.Information("App", $"Cierre con código {e.ApplicationExitCode}.");
        AppLog.Close();
    }

    /// <summary>
    /// Espera un apagado asíncrono desde OnExit. Se corre fuera del hilo de la interfaz:
    /// esperarlo con GetResult en ese hilo trababa el cierre (sus continuaciones
    /// volvían al mismo hilo bloqueado) y el proceso quedaba vivo sin ventana.
    /// </summary>
    private static void RunOffUiThread(Func<ValueTask> dispose)
    {
        if (!Task.Run(async () => await dispose()).Wait(shutdown_timeout))
        {
            AppLog.Information("App", "Un servicio no terminó a tiempo al cerrar; se sale igual.");
        }
    }

    // Un respaldo en curso se cancela: el archivo .partial no queda como respaldo.
    private void StopBackupScheduler()
    {
        if (_backup_scheduler is null)
        {
            return;
        }

        try
        {
            RunOffUiThread(_backup_scheduler.DisposeAsync);
        }
        catch (Exception exception)
        {
            LogException("BackupStop", exception);
        }

        _backup_scheduler = null;
    }

    /// <summary>Otra copia de la app pidió mostrar la ventana (ver <see cref="SingleInstanceGuard"/>).</summary>
    internal void ShowFromOtherInstance() => ShowMainWindow();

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
            "La aplicación sigue en la bandeja; las alertas y el asistente continúan activos.");
    }

    private void OnAssistantStatusChanged(object? sender, EventArgs e) =>
        UpdateAssistantStatus();

    private void UpdateAssistantStatus()
    {
        var host = _assistant_host;
        var window = _main_window;
        var view_model = _main_view_model;
        if (host is null || window is null || view_model is null)
        {
            return;
        }

        if (!window.Dispatcher.CheckAccess())
        {
            window.Dispatcher.BeginInvoke(UpdateAssistantStatus);
            return;
        }

        var status = host.Status;
        var label = status.State switch
        {
            AssistantHostState.Running => "activo",
            AssistantHostState.Remote => "en el servidor",
            AssistantHostState.MissingCredentials => "sin credenciales",
            AssistantHostState.Error => "con error",
            _ => "inactivo"
        };
        view_model.SetAssistantStatus($"Asistente: {label}");

        if (status.State == AssistantHostState.Error)
        {
            if (!_assistant_error_shown && _tray_icon is not null)
            {
                _assistant_error_shown = true;
                _tray_icon.ShowBalloon("Asistente de Telegram con error", status.Message);
            }

            return;
        }

        _assistant_error_shown = false;
    }

    /// <param name="restart">Al terminar arranca una copia nueva (cambio de hogar, cierre de sesión, mantenimiento).</param>
    private async void ExitApplication(bool restart = false)
    {
        if (_is_exiting)
        {
            return;
        }

        _is_exiting = true;
        _tray_icon?.Dispose();
        _tray_icon = null;
        _main_window?.AllowClose();

        if (_assistant_host is not null)
        {
            _assistant_host.StatusChanged -= OnAssistantStatusChanged;
            _main_view_model = null;
            try
            {
                await _assistant_host.DisposeAsync();
            }
            catch (Exception exception)
            {
                LogException("AssistantHostStop", exception);
            }

            _assistant_host = null;
        }

        if (_alert_evaluation is not null)
        {
            try
            {
                await _alert_evaluation.DisposeAsync();
            }
            catch (Exception exception)
            {
                LogException("AlertEvaluationStop", exception);
            }

            _alert_evaluation = null;
        }

        StopBackupScheduler();
        if (restart)
        {
            AppRestart.StartNewInstance();
        }

        Shutdown(0);
    }

    // Un error en la interfaz se registra y se avisa con un mensaje amable; la
    // app sigue abierta en lugar de cerrarse sin explicación.
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (_is_exiting)
        {
            LogException("DispatcherUnhandledException", e.Exception);
            return;
        }

        _error_policy.Report(
            "DispatcherUnhandledException",
            e.Exception,
            message => MessageBox.Show(message, UnhandledErrorPolicy.title, MessageBoxButton.OK, MessageBoxImage.Warning));
        e.Handled = true;
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            AppLog.Fatal("AppDomainUnhandledException", ex);
        }

        if (e.IsTerminating)
        {
            AppLog.Close();
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogException("UnobservedTaskException", e.Exception);
        e.SetObserved();
    }

    private static void LogException(string source, Exception ex) => AppLog.Error(source, ex);
}
