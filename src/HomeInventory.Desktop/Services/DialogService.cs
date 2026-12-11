using System.IO;
using System.Windows;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Views;
using Microsoft.Win32;

namespace HomeInventory.Desktop.Services;

public sealed class DialogService : IDialogService
{
    private readonly SessionService _session;
    private readonly IInventoryService _inventory_service;
    private readonly IThemeService _theme_service;
    private readonly AssistantSettingsService? _assistant_settings;
    private readonly AssistantHostService? _assistant_host;
    private readonly SecurityService? _security;

    public DialogService(
        SessionService session,
        IInventoryService inventory_service,
        IThemeService theme_service,
        AssistantSettingsService? assistant_settings = null,
        AssistantHostService? assistant_host = null,
        SecurityService? security = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _inventory_service = inventory_service ?? throw new ArgumentNullException(nameof(inventory_service));
        _theme_service = theme_service ?? throw new ArgumentNullException(nameof(theme_service));
        _assistant_settings = assistant_settings;
        _assistant_host = assistant_host;
        _security = security;
    }

    /// <summary>Cambio entre esta PC y la nube (T-15.03); la raíz de composición lo asigna.</summary>
    public DataLocationService? DataLocation { get; init; }

    public HouseholdSwitchService? Households { get; init; }

    public bool Confirm(string title, string message)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        var window = new ConfirmWindow(title, message);
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true;
    }

    public string? PromptText(string title, string message, string initial_value)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        var window = new TextPromptWindow(title, message, initial_value);
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true ? window.Value : null;
    }

    public void ShowError(string message)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is null)
        {
            MessageBox.Show(message, "Inventario del Hogar", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            MessageBox.Show(owner, message, "Inventario del Hogar", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public void ShowInfo(string message)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is null)
        {
            MessageBox.Show(message, "Inventario del Hogar", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(owner, message, "Inventario del Hogar", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    public string? PickImageFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Seleccionar foto del artículo",
            Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.webp|Todos los archivos|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog(System.Windows.Application.Current?.MainWindow) == true ? dialog.FileName : null;
    }

    public ItemEditorResult? ShowItemEditor(ItemEditorContext context)
    {
        var window = new ItemEditorWindow(context);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true ? window.Result : null;
    }

    public SpaceEditorResult? ShowSpaceEditor(SpaceEditorContext context)
    {
        var window = new SpaceEditorWindow(context);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true ? window.Result : null;
    }

    public bool ShowChangePassword()
    {
        var window = new ChangePasswordWindow(_session);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true;
    }

    public bool ShowPreferences()
    {
        var window = new PreferencesWindow(
            _inventory_service,
            _theme_service,
            _assistant_settings,
            _assistant_host,
            _session.UserId);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true;
    }

    public bool ShowLoans()
    {
        var window = new LoansWindow(_inventory_service);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
        return window.HasChanges;
    }

    public async Task<bool> ShowLoansPanelAsync()
    {
        if (PanelHost is not { } host)
        {
            return ShowLoans();
        }

        if (TryToggleClosed(host, PanelKeys.loans))
        {
            return false;
        }

        var panel = new LoansPanel(_inventory_service, confirm: Confirm);
        await host.ShowPanelAsync(new PanelRequest(
            PanelKeys.loans, "Préstamos", FindGeometry("IconLoanGeometry"), panel, 560, FullHeight: true));
        return panel.HasChanges;
    }

    public async Task<SearchResultDto?> ShowItemsPanelAsync()
    {
        if (PanelHost is not { } host || TryToggleClosed(host, PanelKeys.items))
        {
            return null;
        }

        var panel = new ItemsPanel(_inventory_service);
        await host.ShowPanelAsync(new PanelRequest(
            PanelKeys.items, "Artículos", FindGeometry("IconBoxGeometry"), panel, 560, FullHeight: true));
        return panel.PickedItem?.ToSearchResult();
    }

    public async Task<bool> ShowNotificationsPanelAsync()
    {
        if (PanelHost is not { } host)
        {
            return ShowNotifications();
        }

        if (TryToggleClosed(host, PanelKeys.notifications))
        {
            return false;
        }

        var panel = new NotificationsPanel(_inventory_service);
        await host.ShowPanelAsync(new PanelRequest(
            PanelKeys.notifications, "Notificaciones", FindGeometry("IconBellGeometry"), panel, 440, FullHeight: true));
        return panel.HasChanges;
    }

    public async Task<bool> ShowPreferencesPanelAsync()
    {
        if (PanelHost is not { } host)
        {
            return ShowPreferences();
        }

        if (TryToggleClosed(host, PanelKeys.preferences))
        {
            return false;
        }

        var panel = new PreferencesPanel(
            _inventory_service,
            _theme_service,
            _assistant_settings,
            _assistant_host,
            _session.UserId);
        await host.ShowPanelAsync(new PanelRequest(
            PanelKeys.preferences, "Configuración", FindGeometry("IconSettingsGeometry"), panel, 480, FullHeight: true));
        return panel.Saved;
    }

    public async Task<bool> ShowAccountPanelAsync()
    {
        if (PanelHost is not { } host)
        {
            return ShowChangePassword();
        }

        if (TryToggleClosed(host, PanelKeys.account))
        {
            return false;
        }

        // Cerrar sesión reinicia la app de forma ordenada: la copia nueva abre el inicio de sesión.
        var panel = new AccountPanel(_session, AppRestart.Restart);
        await host.ShowPanelAsync(new PanelRequest(
            PanelKeys.account, "Cuenta", FindGeometry("IconAccountGeometry"), panel, 360));
        return panel.PasswordChanged;
    }

    public async Task ShowSecurityPanelAsync()
    {
        if (PanelHost is not { } host || _security is null)
        {
            return;
        }

        if (!_session.IsAdministrator)
        {
            ShowError(RolePolicy.AdministratorRequired.Message);
            return;
        }

        if (TryToggleClosed(host, PanelKeys.security))
        {
            return;
        }

        var panel = new SecurityPanel(_security, this, PickRecoveryKeyPath, AppRestart.Restart, PickBackupFolder, _session, DataLocation, Households);
        await host.ShowPanelAsync(new PanelRequest(
            PanelKeys.security, "Seguridad y respaldo", FindGeometry("IconShieldGeometry"), panel, 480, FullHeight: true));
    }

    public async Task ShowAuditPanelAsync()
    {
        if (!_session.IsAdministrator)
        {
            ShowError(RolePolicy.AdministratorRequired.Message);
            return;
        }

        if (PanelHost is { } host)
        {
            if (TryToggleClosed(host, PanelKeys.audit))
            {
                return;
            }

            await host.ShowPanelAsync(new PanelRequest(
                PanelKeys.audit, "Auditoría", FindGeometry("IconAuditGeometry"), AuditPanel.Create(_session), 600, FullHeight: true));
            return;
        }

        var window = AuditWindow.Create(_session);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
    }

    private static string? PickBackupFolder(string initial_directory)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Carpeta para los respaldos",
            InitialDirectory = Directory.Exists(initial_directory) ? initial_directory : string.Empty
        };

        return dialog.ShowDialog(System.Windows.Application.Current?.MainWindow) == true ? dialog.FolderName : null;
    }

    private static string? PickRecoveryKeyPath()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Guardar clave de recuperación",
            FileName = "clave-recuperacion-inventario.txt",
            Filter = "Texto (*.txt)|*.txt",
            AddExtension = true
        };

        return dialog.ShowDialog(System.Windows.Application.Current?.MainWindow) == true ? dialog.FileName : null;
    }

    /// <summary>La ventana principal muestra los paneles; sin ella se usan ventanas.</summary>
    private static IPanelHost? PanelHost => System.Windows.Application.Current?.MainWindow as IPanelHost;

    // El segundo clic en el botón de un panel abierto lo cierra.
    private static bool TryToggleClosed(IPanelHost host, string key)
    {
        if (host.OpenPanelKey != key)
        {
            return false;
        }

        host.ClosePanel();
        return true;
    }

    private static System.Windows.Media.Geometry? FindGeometry(string key) =>
        System.Windows.Application.Current?.TryFindResource(key) as System.Windows.Media.Geometry;

    public bool ShowNotifications()
    {
        var window = new NotificationsWindow(_inventory_service);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
        return window.HasChanges;
    }

    public void ShowScene3D(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        Guid? highlight_space_id = null)
    {
        var window = new Scene3DWindow(layout, viewed_space_id, highlight_space_id);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
    }
}
