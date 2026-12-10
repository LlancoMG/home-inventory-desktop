using System.Globalization;
using System.IO;
using System.Windows;
using HomeInventory.Infrastructure.Backup;

namespace HomeInventory.Desktop.Views;

/// <summary>Fila de la lista de respaldos.</summary>
public sealed record BackupRow(BackupInfo Backup, string Title, string Detail)
{
    public static BackupRow From(BackupInfo backup) => new(
        backup,
        backup.CreatedAtUtc.ToLocalTime().ToString("dddd d 'de' MMMM, HH:mm", CultureInfo.GetCultureInfo("es-AR")),
        $"{FormatSize(backup.SizeBytes)} · {backup.PhotoCount} archivos de fotos · {Path.GetFileName(backup.Path)}");

    public static string FormatSize(long size_bytes) => size_bytes switch
    {
        < 1024 => $"{size_bytes} B",
        < 1024 * 1024 => $"{size_bytes / 1024d:0.#} KB",
        _ => $"{size_bytes / (1024d * 1024d):0.#} MB"
    };
}

public partial class SecurityPanel
{
    private bool _is_backup_busy;

    private void RefreshBackups()
    {
        var backups = _security.Backups;
        var settings = backups.LoadSettings();
        DestinationText.Text = backups.DestinationDirectory;
        AutomaticBox.IsChecked = settings.IsAutomatic;
        LastBackupText.Text = DescribeLastBackup(settings);

        var rows = backups.ListBackups().Select(BackupRow.From).ToList();
        BackupsList.ItemsSource = rows;
        if (rows.Count > 0 && BackupsList.SelectedIndex < 0)
        {
            BackupsList.SelectedIndex = 0;
        }

        EmptyBackupsText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var is_restore_pending = backups.IsRestorePending;
        CancelRestoreButton.Visibility = is_restore_pending ? Visibility.Visible : Visibility.Collapsed;
        UpdateBackupButtons();
    }

    public static string DescribeLastBackup(BackupSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var last = settings.LastBackupAtUtc is { } last_backup
            ? $"Último respaldo: {last_backup.ToLocalTime():dd/MM/yyyy HH:mm}."
            : "Todavía no se hizo ningún respaldo.";
        return settings.LastError is { Length: > 0 } error
            ? $"{last} El último intento falló: {error}"
            : last;
    }

    private void OnChangeFolderClick(object sender, RoutedEventArgs e)
    {
        ClearMessages();
        var folder = _pick_backup_folder(_security.Backups.DestinationDirectory);
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        _security.Backups.SaveSettings(folder, AutomaticBox.IsChecked == true);
        RefreshBackups();
        ShowMessage("Carpeta de respaldos actualizada.");
    }

    private void OnAutomaticClick(object sender, RoutedEventArgs e)
    {
        ClearMessages();
        var backups = _security.Backups;
        backups.SaveSettings(backups.LoadSettings().DestinationDirectory, AutomaticBox.IsChecked == true);
        ShowMessage(AutomaticBox.IsChecked == true
            ? "El respaldo automático queda activo: se hace una vez por día."
            : "El respaldo automático quedó desactivado.");
    }

    private async void OnBackupNowClick(object sender, RoutedEventArgs e) => await BackupNowAsync();

    private async void OnVerifyClick(object sender, RoutedEventArgs e) => await VerifySelectedAsync();

    private async void OnRestoreClick(object sender, RoutedEventArgs e) => await RestoreSelectedAsync();

    private void OnCancelRestoreClick(object sender, RoutedEventArgs e)
    {
        ClearMessages();
        _security.Backups.CancelRestore();
        RefreshBackups();
        ShowMessage("Se canceló la restauración pendiente.");
    }

    public async Task BackupNowAsync()
    {
        ClearMessages();
        SetBackupBusy(true);
        try
        {
            var result = await Task.Run(() => _security.Backups.CreateBackupAsync());
            if (result.Verification.IsValid)
            {
                ShowMessage($"Respaldo creado y verificado: {Path.GetFileName(result.Backup.Path)}.");
            }
            else
            {
                ShowError($"El respaldo se creó pero no pasó la verificación: {result.Verification.Message}");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowError($"No se pudo crear el respaldo: {exception.Message}");
        }
        finally
        {
            SetBackupBusy(false);
            RefreshBackups();
        }
    }

    public async Task VerifySelectedAsync()
    {
        ClearMessages();
        if (BackupsList.SelectedItem is not BackupRow row)
        {
            return;
        }

        SetBackupBusy(true);
        try
        {
            var verification = await Task.Run(() => _security.Backups.VerifyAsync(row.Backup.Path));
            if (verification.IsValid)
            {
                ShowMessage(verification.Message);
            }
            else
            {
                ShowError(verification.Message);
            }
        }
        finally
        {
            SetBackupBusy(false);
        }
    }

    /// <summary>
    /// Verifica el respaldo (pidiendo su clave de recuperación si se hizo con
    /// otra) y deja la restauración pedida para el reinicio.
    /// </summary>
    public async Task RestoreSelectedAsync()
    {
        ClearMessages();
        if (BackupsList.SelectedItem is not BackupRow row)
        {
            return;
        }

        var confirmed = _dialogs.Confirm(
            "Restaurar respaldo",
            $"Se reemplazarán la base y las fotos por las del respaldo del {row.Title}. "
            + "Lo que cambiaste después se perderá, aunque antes se guarda una copia de los datos actuales.\n\n"
            + "La restauración se aplica al reiniciar la app. ¿Continuar?");
        if (!confirmed)
        {
            return;
        }

        SetBackupBusy(true);
        try
        {
            var verification = await Task.Run(() => _security.Backups.RequestRestoreAsync(row.Backup.Path));
            if (!verification.IsValid && !verification.IsSameKey && verification.Manifest is not null)
            {
                var recovery_key = _dialogs.PromptText(
                    "Clave de recuperación del respaldo",
                    "Este respaldo se hizo con otra clave (en otra PC o antes de cambiarla). Pega su clave de recuperación.",
                    string.Empty);
                if (string.IsNullOrWhiteSpace(recovery_key))
                {
                    return;
                }

                verification = await Task.Run(() => _security.Backups.RequestRestoreAsync(row.Backup.Path, recovery_key));
            }

            if (!verification.IsValid)
            {
                ShowError($"No se puede restaurar: {verification.Message}");
                return;
            }

            RefreshBackups();
            if (_dialogs.Confirm("Reiniciar ahora", "El respaldo está verificado. ¿Reiniciar ahora para restaurarlo?"))
            {
                CloseRequested?.Invoke(this, EventArgs.Empty);
                _restart_application();
                return;
            }

            ShowMessage("La restauración se aplicará la próxima vez que se inicie la app.");
        }
        finally
        {
            SetBackupBusy(false);
        }
    }

    private void SetBackupBusy(bool is_busy)
    {
        _is_backup_busy = is_busy;
        UpdateBackupButtons();
    }

    private void UpdateBackupButtons()
    {
        var has_selection = BackupsList.Items.Count > 0;
        BackupNowButton.IsEnabled = !_is_backup_busy;
        ChangeFolderButton.IsEnabled = !_is_backup_busy;
        VerifyButton.IsEnabled = !_is_backup_busy && has_selection;
        RestoreButton.IsEnabled = !_is_backup_busy && has_selection;
    }
}
