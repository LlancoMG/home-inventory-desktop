using System.IO;
using System.Windows;
using System.Windows.Controls;
using HomeInventory.Desktop.Services;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Panel desplegable «Seguridad y respaldo»: clave de cifrado y respaldos. Solo muestra
/// y confirma; el trabajo lo hace <see cref="SecurityService"/>.
/// </summary>
public partial class SecurityPanel : UserControl, IPanelContent
{
    private readonly SecurityService _security;
    private readonly IDialogService _dialogs;
    private readonly Func<string?> _pick_recovery_key_path;
    private readonly Action _restart_application;
    private readonly Func<string, string?> _pick_backup_folder;
    private readonly SessionService? _session;

    public SecurityPanel(
        SecurityService security,
        IDialogService dialogs,
        Func<string?> pick_recovery_key_path,
        Action restart_application,
        Func<string, string?>? pick_backup_folder = null,
        SessionService? session = null,
        DataLocationService? data_location = null,
        HouseholdSwitchService? households = null)
    {
        _security = security ?? throw new ArgumentNullException(nameof(security));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _pick_recovery_key_path = pick_recovery_key_path ?? throw new ArgumentNullException(nameof(pick_recovery_key_path));
        _restart_application = restart_application ?? throw new ArgumentNullException(nameof(restart_application));
        _pick_backup_folder = pick_backup_folder ?? (_ => null);
        _session = session;
        InitializeComponent();
        // Se engancha aquí y no en el XAML: la prueba de humo carga el XAML sin code-behind.
        MembersList.SelectionChanged += OnMemberSelectionChanged;

        if (households is not null)
        {
            SectionsPanel.Children.Insert(0, new HouseholdsSection(
                households, dialogs, restart_application, can_create: session?.IsAdministrator == true));
        }

        if (data_location is not null)
        {
            SectionsPanel.Children.Insert(0, new DataLocationSection(data_location, dialogs, restart_application));
            if (data_location.IsCloud)
            {
                // La clave y los respaldos son de la base local; en la nube los
                // respaldos los hace el servidor (docker-compose, pg_dump diario).
                KeySection.Visibility = Visibility.Collapsed;
                BackupSection.Visibility = Visibility.Collapsed;
                BackupTab.Visibility = Visibility.Collapsed;
            }
        }

        DataTab.Visibility = SectionsPanel.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SectionTabs.SelectedItem = SectionTabs.Items.Cast<TabItem>().First(tab => tab.Visibility == Visibility.Visible);
    }

    public event EventHandler? CloseRequested;

    private void OnLoaded(object sender, RoutedEventArgs e) => Refresh();

    /// <summary>Vuelve a leer el estado de la clave y de los respaldos.</summary>
    public void Refresh()
    {
        RefreshRotationState();
        RefreshBackups();
        _ = RefreshMembersAsync();
    }

    private void OnExportKeyClick(object sender, RoutedEventArgs e)
    {
        ClearMessages();
        var path = _pick_recovery_key_path();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            _security.ExportRecoveryKey(path);
            ShowMessage($"Clave de recuperación guardada en {Path.GetFileName(path)}. Guárdala fuera de esta PC.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowError($"No se pudo guardar el archivo: {exception.Message}");
        }
    }

    private void OnRotateKeyClick(object sender, RoutedEventArgs e)
    {
        ClearMessages();
        var confirmed = _dialogs.Confirm(
            "Cambiar la clave de cifrado",
            "Se generará una clave nueva y, al reiniciar la app, se volverán a cifrar la base y las fotos. "
            + "Antes se copia la base y, si algo falla, se vuelve a la clave anterior.\n\n"
            + "Después tendrás que exportar la nueva clave de recuperación. ¿Continuar?");
        if (!confirmed)
        {
            return;
        }

        _security.RequestKeyRotation();
        RefreshRotationState();
        if (_dialogs.Confirm("Reiniciar ahora", "El cambio de clave se aplica al iniciar la app. ¿Reiniciar ahora?"))
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
            _restart_application();
        }
    }

    private void OnCancelRotationClick(object sender, RoutedEventArgs e)
    {
        ClearMessages();
        _security.CancelKeyRotation();
        RefreshRotationState();
        ShowMessage("Se canceló el cambio de clave pendiente.");
    }

    private void RefreshRotationState()
    {
        var is_pending = _security.IsKeyRotationPending;
        RotateKeyButton.IsEnabled = !is_pending;
        CancelRotationButton.Visibility = is_pending ? Visibility.Visible : Visibility.Collapsed;
        RotationStatusText.Text = is_pending
            ? "Cambio de clave pendiente: se aplicará la próxima vez que se inicie la app."
            : string.Empty;
        RotationStatusText.Visibility = is_pending ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClearMessages()
    {
        MessageText.Visibility = Visibility.Collapsed;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private void ShowMessage(string message)
    {
        MessageText.Text = message;
        MessageText.Visibility = Visibility.Visible;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
