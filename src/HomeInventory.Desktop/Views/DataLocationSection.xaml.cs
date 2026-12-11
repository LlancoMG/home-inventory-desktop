using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using HomeInventory.Desktop.Services;
using HomeInventory.Infrastructure.Cloud;
using Microsoft.Win32;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Sección «Ubicación de los datos» del panel de seguridad (T-15.03): elegir
/// entre esta PC y la nube y migrar los datos. El trabajo lo hace
/// <see cref="DataLocationService"/>; aquí solo se piden datos y confirmaciones.
/// </summary>
public partial class DataLocationSection : UserControl
{
    private readonly DataLocationService _service;
    private readonly IDialogService _dialogs;
    private readonly Action _restart_application;

    public DataLocationSection(DataLocationService service, IDialogService dialogs, Action restart_application)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _restart_application = restart_application ?? throw new ArgumentNullException(nameof(restart_application));
        InitializeComponent();
        Fill(_service.Saved.Cloud);
        CurrentText.Text = _service.Describe();
        MoveToCloudButton.Visibility = _service.IsCloud ? Visibility.Collapsed : Visibility.Visible;
        MoveToLocalButton.Visibility = _service.IsCloud ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Fill(CloudConnectionSettings? settings)
    {
        HostBox.Text = settings?.Host ?? string.Empty;
        PortBox.Text = (settings?.Port ?? CloudConnectionSettings.default_port).ToString(CultureInfo.InvariantCulture);
        DatabaseBox.Text = settings?.Database ?? CloudConnectionSettings.default_database;
        UserBox.Text = settings?.Username ?? CloudConnectionSettings.default_username;
        PasswordBox.Password = settings?.Password ?? string.Empty;
        DataKeyBox.Password = settings?.DataKeyBase64 ?? string.Empty;
        SetCertificate(settings?.RootCertificatePath);
    }

    public CloudConnectionSettings ReadSettings() => new(
        HostBox.Text.Trim(),
        int.TryParse(PortBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) ? port : 0,
        DatabaseBox.Text.Trim(),
        UserBox.Text.Trim(),
        PasswordBox.Password,
        DataKeyBox.Password.Trim(),
        string.IsNullOrWhiteSpace(CertificateBox.Text) ? null : CertificateBox.Text);

    private void SetCertificate(string? path)
    {
        CertificateBox.Text = path ?? string.Empty;
        CertificateHintText.Visibility = string.IsNullOrWhiteSpace(path) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPickCertificateClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = UiTextOrDefault("DataLocation_Certificado"),
            Filter = "Certificado (*.crt;*.pem)|*.crt;*.pem|Todos los archivos (*.*)|*.*"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            SetCertificate(dialog.FileName);
        }
    }

    private void OnClearCertificateClick(object sender, RoutedEventArgs e) => SetCertificate(null);

    private async void OnTestClick(object sender, RoutedEventArgs e)
    {
        await RunBusyAsync(async () =>
        {
            var probe = await _service.ProbeAsync(ReadSettings());
            if (probe.IsFailure)
            {
                ShowStatus(probe.Error!.Message, is_error: true);
                return;
            }

            ShowStatus(
                probe.Value!.HasData
                    ? $"Conexión correcta. La base en la nube ya tiene {probe.Value.HouseholdIds.Count} hogar(es)."
                    : "Conexión correcta. La base en la nube está vacía.",
                is_error: false);
        });
    }

    private async void OnMoveToCloudClick(object sender, RoutedEventArgs e)
    {
        var settings = ReadSettings();
        await RunBusyAsync(async () =>
        {
            var probe = await _service.ProbeAsync(settings);
            if (probe.IsFailure)
            {
                ShowStatus(probe.Error!.Message, is_error: true);
                return;
            }

            var choice = ExistingCloudDataChoice.Abort;
            if (probe.Value!.HasData)
            {
                choice = AskExistingDataChoice();
                if (choice == ExistingCloudDataChoice.Abort)
                {
                    ShowStatus("No se cambió nada.", is_error: false);
                    return;
                }
            }
            else if (!_dialogs.Confirm(
                "Pasar a la nube",
                "Se copiarán todos los datos, las fotos y los ajustes del asistente a la nube, y la app se reiniciará. Los datos de esta PC no se borran. ¿Continuar?"))
            {
                return;
            }

            var progress = new Progress<string>(message => ShowStatus(message, is_error: false));
            var moved = await _service.MoveToCloudAsync(settings, choice, progress);
            if (moved.IsFailure)
            {
                ShowStatus(moved.Error!.Message, is_error: true);
                return;
            }

            _dialogs.ShowInfo(DescribeSummary("Los datos ya están en la nube.", moved.Value) +
                " Desde ahora el asistente y los avisos corren en el servidor. La app se va a reiniciar.");
            _restart_application();
        });
    }

    private async void OnMoveToLocalClick(object sender, RoutedEventArgs e)
    {
        if (!_dialogs.Confirm(
            "Volver a esta PC",
            "Se copiarán los datos de la nube a esta PC y la app se reiniciará. La base local anterior se guarda aparte con otro nombre y la nube conserva sus datos. Mientras la app use esta PC, el asistente de Telegram solo funciona con la PC encendida. ¿Continuar?"))
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            var progress = new Progress<string>(message => ShowStatus(message, is_error: false));
            var moved = await _service.MoveToLocalAsync(progress);
            if (moved.IsFailure)
            {
                ShowStatus(moved.Error!.Message, is_error: true);
                return;
            }

            _dialogs.ShowInfo(DescribeSummary("Los datos ya están en esta PC.", moved.Value) + " La app se va a reiniciar.");
            _restart_application();
        });
    }

    private ExistingCloudDataChoice AskExistingDataChoice()
    {
        if (_dialogs.Confirm(
            "La nube ya tiene datos",
            "La base en la nube ya tiene datos (por ejemplo, de una migración anterior). ¿Quieres usar los datos que ya están en la nube, sin copiar los de esta PC?"))
        {
            return ExistingCloudDataChoice.UseCloudData;
        }

        return _dialogs.Confirm(
            "Reemplazar los datos de la nube",
            "¿Vaciar la base en la nube y copiar los datos de esta PC? Lo que hoy está en la nube se pierde y no se puede deshacer.")
            ? ExistingCloudDataChoice.ReplaceWithLocal
            : ExistingCloudDataChoice.Abort;
    }

    public static string DescribeSummary(string headline, InventoryMigrationSummary? summary) =>
        summary is null
            ? headline
            : $"{headline} Se copiaron {summary.Rows} registros, {summary.Photos} fotos y {summary.IndexedItems} artículos al índice de búsqueda" +
              (summary.MissingPhotos > 0 ? $"; {summary.MissingPhotos} fotos ya faltaban en el origen." : ".");

    private async Task RunBusyAsync(Func<Task> action)
    {
        SetBusy(true);
        try
        {
            await action();
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool is_busy)
    {
        BusyBar.Visibility = is_busy ? Visibility.Visible : Visibility.Collapsed;
        TestButton.IsEnabled = !is_busy;
        MoveToCloudButton.IsEnabled = !is_busy;
        MoveToLocalButton.IsEnabled = !is_busy;
    }

    private void ShowStatus(string message, bool is_error)
    {
        StatusText.Text = message;
        StatusText.Style = (Style)FindResource(is_error ? "ErrorText" : "MutedText");
        StatusText.Visibility = Visibility.Visible;
    }

    private static string UiTextOrDefault(string key) => HomeInventory.Desktop.Resources.UiText.Get(key);
}
