using System.IO;
using System.Windows;
using System.Windows.Controls;
using HomeInventory.Desktop.Services;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Panel desplegable «Seguridad y respaldo»: clave de cifrado. Solo muestra
/// y confirma; el trabajo lo hace <see cref="SecurityService"/>.
/// </summary>
public partial class SecurityPanel : UserControl, IPanelContent
{
    private readonly SecurityService _security;
    private readonly IDialogService _dialogs;
    private readonly Func<string?> _pick_recovery_key_path;
    private readonly Action _restart_application;

    public SecurityPanel(
        SecurityService security,
        IDialogService dialogs,
        Func<string?> pick_recovery_key_path,
        Action restart_application)
    {
        _security = security ?? throw new ArgumentNullException(nameof(security));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _pick_recovery_key_path = pick_recovery_key_path ?? throw new ArgumentNullException(nameof(pick_recovery_key_path));
        _restart_application = restart_application ?? throw new ArgumentNullException(nameof(restart_application));
        InitializeComponent();
    }

    public event EventHandler? CloseRequested;

    private void OnLoaded(object sender, RoutedEventArgs e) => RefreshRotationState();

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
