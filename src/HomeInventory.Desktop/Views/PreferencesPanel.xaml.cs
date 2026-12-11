using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Items;
using UserThemeMode = HomeInventory.Domain.Users.ThemeMode;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Panel desplegable de configuración: tema, idioma, unidad por defecto y el
/// asistente opcional de Telegram. Es el mismo contenido que tenía la ventana
/// de preferencias, ahora dentro de la ventana principal.
/// </summary>
public partial class PreferencesPanel : UserControl, IPanelContent
{
    private readonly IInventoryService _inventory_service;
    private readonly IThemeService _theme_service;
    private readonly AssistantSettingsService? _assistant_settings;
    private readonly AssistantHostService? _assistant_host;
    private readonly Guid _current_user_id;

    public PreferencesPanel(
        IInventoryService inventory_service,
        IThemeService theme_service,
        AssistantSettingsService? assistant_settings = null,
        AssistantHostService? assistant_host = null,
        Guid current_user_id = default)
    {
        _inventory_service = inventory_service ?? throw new ArgumentNullException(nameof(inventory_service));
        _theme_service = theme_service ?? throw new ArgumentNullException(nameof(theme_service));
        _assistant_settings = assistant_settings;
        _assistant_host = assistant_host;
        _current_user_id = current_user_id;
        InitializeComponent();
        VersionText.Text = AppVersionInfo.Label;

        ThemeBox.ItemsSource = Enum.GetValues<UserThemeMode>()
            .Select(theme => new ThemeOption(theme, DisplayText.ForTheme(theme)))
            .ToList();
        LanguageBox.ItemsSource = new List<LanguageOption>
        {
            new("es", "Español (es)")
        };
        UnitBox.ItemsSource = Enum.GetValues<UnitOfMeasure>()
            .Select(unit => new UnitOption(unit, DisplayText.ForUnit(unit)))
            .ToList();

        NotificationFrequencyBox.ItemsSource = Enum.GetValues<AssistantNotificationFrequency>()
            .Select(frequency => new NotificationFrequencyOption(frequency, DescribeFrequency(frequency)))
            .ToList();
        NotificationTimeBox.ItemsSource = Enumerable.Range(0, 48)
            .Select(half_hour => new TimeOnly(half_hour / 2, half_hour % 2 * 30))
            .Select(time => new NotificationTimeOption(time, time.ToString("HH:mm", CultureInfo.InvariantCulture)))
            .ToList();
        NotificationFrequencyBox.SelectionChanged += OnNotificationScheduleChanged;
        NotificationTimeBox.SelectionChanged += OnNotificationScheduleChanged;

        if (_assistant_settings is null)
        {
            AssistantPanel.Visibility = Visibility.Collapsed;
        }
    }

    public event EventHandler? CloseRequested;

    // Los avisos de confirmación se abren sobre la ventana principal.
    private Window OwnerWindow =>
        Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow!;

    /// <summary>Se guardaron las preferencias.</summary>
    public bool Saved { get; private set; }

    private void OnCancelClick(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);

    private void OnErrorLogClick(object sender, RoutedEventArgs e)
    {
        var window = ErrorLogWindow.Create();
        window.Owner = OwnerWindow;
        window.ShowDialog();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_assistant_host is not null)
        {
            _assistant_host.StatusChanged += OnAssistantStatusChanged;
        }

        var result = await _inventory_service.GetPreferencesAsync();
        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
            return;
        }

        var preferences = result.Value!;
        ThemeBox.SelectedValue = preferences.Theme;
        LanguageBox.SelectedValue = preferences.Language;
        UnitBox.SelectedValue = preferences.DefaultUnit;

        await LoadAssistantSettingsAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_assistant_host is not null)
        {
            _assistant_host.StatusChanged -= OnAssistantStatusChanged;
        }
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        AssistantMessageText.Visibility = Visibility.Collapsed;

        if (ThemeBox.SelectedValue is not UserThemeMode theme)
        {
            ShowError("Selecciona un tema.");
            return;
        }

        if (LanguageBox.SelectedValue is not string language)
        {
            ShowError("Selecciona un idioma.");
            return;
        }

        if (UnitBox.SelectedValue is not UnitOfMeasure unit)
        {
            ShowError("Selecciona una unidad por defecto.");
            return;
        }

        SetBusy(true);
        var result = await _inventory_service.UpdatePreferencesAsync(
            new UpdatePreferencesCommand(theme, language, unit));
        if (result.IsFailure)
        {
            SetBusy(false);
            ShowError(result.Error!.Message);
            return;
        }

        if (_assistant_settings is not null)
        {
            var assistant_error = await SaveAssistantAsync();
            if (assistant_error is not null)
            {
                SetBusy(false);
                ShowError(assistant_error);
                return;
            }
        }

        SetBusy(false);
        _theme_service.Apply(theme == UserThemeMode.Dark);
        Saved = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private async Task<string?> SaveAssistantAsync()
    {
        var settings = _assistant_settings!;
        var token = TelegramTokenBox.Password;
        if (!string.IsNullOrWhiteSpace(token))
        {
            var saved = await settings.SetTelegramTokenAsync(token);
            if (saved.IsFailure)
            {
                return saved.Error!.Message;
            }

            TelegramTokenBox.Password = string.Empty;
        }

        var key = GeminiKeyBox.Password;
        if (!string.IsNullOrWhiteSpace(key))
        {
            var saved = await settings.SetGeminiKeyAsync(key);
            if (saved.IsFailure)
            {
                return saved.Error!.Message;
            }

            GeminiKeyBox.Password = string.Empty;
        }

        var model = string.IsNullOrWhiteSpace(ModelBox.Text)
            ? AssistantAccessSettings.default_model
            : ModelBox.Text;
        var model_result = await settings.SetModelAsync(model);
        if (model_result.IsFailure)
        {
            return model_result.Error!.Message;
        }

        var schedule = await settings.SetNotificationScheduleAsync(SelectedNotificationSchedule());
        if (schedule.IsFailure)
        {
            return schedule.Error!.Message;
        }

        var groups = await settings.SetAllowGroupsAsync(
            AllowGroupsBox.IsChecked == true);
        if (groups.IsFailure)
        {
            return groups.Error!.Message;
        }

        var enabled = await settings.SetEnabledAsync(
            AssistantEnabledBox.IsChecked == true);
        if (enabled.IsFailure)
        {
            return enabled.Error!.Message;
        }

        await RestartAssistantAsync();
        return null;
    }

    private async Task LoadAssistantSettingsAsync()
    {
        if (_assistant_settings is null)
        {
            return;
        }

        var settings = await _assistant_settings.GetAsync();
        AssistantEnabledBox.IsChecked = settings.Enabled;
        AllowGroupsBox.IsChecked = settings.AllowGroups;
        ModelBox.Text = settings.Model;
        ShowNotificationSchedule(settings.NotificationSchedule);
        TelegramTokenStateText.Text = settings.HasTelegramToken
            ? $"Token guardado: {settings.TelegramTokenMask}"
            : "Sin token guardado.";
        GeminiKeyStateText.Text = settings.HasGeminiKey
            ? $"Clave guardada: {settings.GeminiKeyMask}"
            : "Sin clave guardada.";
        ChatsList.ItemsSource = settings.Chats;
        UpdateAssistantStatusText();
    }

    private void UpdateAssistantStatusText()
    {
        var status = _assistant_host?.Status;
        AssistantStatusText.Text = status is null
            ? "Estado del asistente: detenido."
            : $"Estado del asistente: {DisplayState(status.State)}. {status.Message}";
    }

    private async void OnTestConnectionClick(object sender, RoutedEventArgs e)
    {
        if (_assistant_settings is null || _assistant_host is null)
        {
            return;
        }

        SetBusy(true);
        var result = await _assistant_host.TestConnectionAsync();
        SetBusy(false);

        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
            return;
        }

        ShowAssistantMessage(result.Value!);
    }

    private async void OnDeleteTokenClick(object sender, RoutedEventArgs e)
    {
        if (_assistant_settings is null)
        {
            return;
        }

        if (MessageBox.Show(
            OwnerWindow,
            "¿Borrar el token del bot? El asistente dejará de funcionar hasta que guardes uno nuevo.",
            "Inventario del Hogar",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        SetBusy(true);
        var result = await _assistant_settings.SetTelegramTokenAsync(null);
        if (result.IsSuccess)
        {
            TelegramTokenBox.Password = string.Empty;
            await RestartAssistantAsync();
            await LoadAssistantSettingsAsync();
            ShowAssistantMessage("Token borrado.");
        }

        SetBusy(false);
        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
        }
    }

    private async void OnDeleteKeyClick(object sender, RoutedEventArgs e)
    {
        if (_assistant_settings is null)
        {
            return;
        }

        if (MessageBox.Show(
            OwnerWindow,
            "¿Borrar la clave de Gemini? El asistente no podrá interpretar texto ni fotos.",
            "Inventario del Hogar",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        SetBusy(true);
        var result = await _assistant_settings.SetGeminiKeyAsync(null);
        if (result.IsSuccess)
        {
            GeminiKeyBox.Password = string.Empty;
            await RestartAssistantAsync();
            await LoadAssistantSettingsAsync();
            ShowAssistantMessage("Clave borrada.");
        }

        SetBusy(false);
        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
        }
    }

    private void OnGeneratePairingCodeClick(object sender, RoutedEventArgs e)
    {
        if (_assistant_settings is null)
        {
            return;
        }

        if (_current_user_id == Guid.Empty)
        {
            ShowError("No hay una cuenta de sesión para vincular el chat.");
            return;
        }

        var code = _assistant_settings.GeneratePairingCode(
            _current_user_id,
            DateTimeOffset.UtcNow);
        var expires = DateTime.Now.Add(AssistantPairingService.code_lifetime);
        PairingCodeText.Text =
            $"Código: {code} (vence a las {expires:HH:mm}). " +
            "Enviá /vincular " + code + " al bot desde el chat del hogar. " +
            "Es de un solo uso.";
        ShowAssistantMessage("Código de vinculación generado.");
    }

    private async void OnRevokeChatClick(object sender, RoutedEventArgs e)
    {
        if (_assistant_settings is null)
        {
            return;
        }

        if (ChatsList.SelectedItem is not AssistantChatAccess chat)
        {
            ShowError("Selecciona un chat de la lista.");
            return;
        }

        if (MessageBox.Show(
            OwnerWindow,
            $"¿Quitar el acceso al chat {chat.ChatId}?",
            "Inventario del Hogar",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        SetBusy(true);
        var result = await _assistant_settings.RevokeChatAsync(chat.ChatId);
        SetBusy(false);
        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
            return;
        }

        await LoadAssistantSettingsAsync();
        ShowAssistantMessage("Acceso revocado. El chat ya no recibirá respuestas.");
    }

    private async Task RestartAssistantAsync()
    {
        if (_assistant_host is not null)
        {
            await _assistant_host.RestartAsync();
            UpdateAssistantStatusText();
        }
    }

    private void OnAssistantStatusChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(UpdateAssistantStatusText);
            return;
        }

        UpdateAssistantStatusText();
    }

    private void SetBusy(bool is_busy)
    {
        ThemeBox.IsEnabled = !is_busy;
        LanguageBox.IsEnabled = !is_busy;
        UnitBox.IsEnabled = !is_busy;
        SaveButton.IsEnabled = !is_busy;
        CancelButton.IsEnabled = !is_busy;

        if (_assistant_settings is null)
        {
            return;
        }

        AssistantEnabledBox.IsEnabled = !is_busy;
        AllowGroupsBox.IsEnabled = !is_busy;
        TelegramTokenBox.IsEnabled = !is_busy;
        GeminiKeyBox.IsEnabled = !is_busy;
        ModelBox.IsEnabled = !is_busy;
        NotificationFrequencyBox.IsEnabled = !is_busy;
        NotificationTimeBox.IsEnabled = !is_busy;
        TestConnectionButton.IsEnabled = !is_busy;
        DeleteTokenButton.IsEnabled = !is_busy;
        DeleteKeyButton.IsEnabled = !is_busy;
        PairingCodeButton.IsEnabled = !is_busy;
        RevokeChatButton.IsEnabled = !is_busy;
        ChatsList.IsEnabled = !is_busy;
    }

    private void ShowNotificationSchedule(AssistantNotificationSchedule schedule)
    {
        NotificationFrequencyBox.SelectedValue = schedule.Frequency;
        // Una hora guardada fuera de la lista (por ejemplo 9:15) se agrega para no perderla.
        if (NotificationTimeBox.ItemsSource is List<NotificationTimeOption> times &&
            times.All(option => option.Value != schedule.StartTime))
        {
            times.Add(new NotificationTimeOption(
                schedule.StartTime,
                schedule.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture)));
            times.Sort((left, right) => left.Value.CompareTo(right.Value));
            NotificationTimeBox.Items.Refresh();
        }

        NotificationTimeBox.SelectedValue = schedule.StartTime;
        UpdateNotificationScheduleText();
    }

    private AssistantNotificationSchedule SelectedNotificationSchedule() =>
        new(
            NotificationFrequencyBox.SelectedValue is AssistantNotificationFrequency frequency
                ? frequency
                : AssistantNotificationSchedule.Default.Frequency,
            NotificationTimeBox.SelectedValue is TimeOnly start_time
                ? start_time
                : AssistantNotificationSchedule.default_start_time);

    private void OnNotificationScheduleChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateNotificationScheduleText();

    private void UpdateNotificationScheduleText()
    {
        var schedule = SelectedNotificationSchedule();
        NotificationScheduleText.Text = schedule.Describe();
        // Sin envíos la hora no se usa.
        NotificationTimeBox.IsEnabled = !schedule.IsOff && NotificationFrequencyBox.IsEnabled;
    }

    internal static string DescribeFrequency(AssistantNotificationFrequency frequency) => frequency switch
    {
        AssistantNotificationFrequency.Off => "No enviar avisos",
        AssistantNotificationFrequency.Instant => "Al instante (y resumen diario)",
        AssistantNotificationFrequency.EveryHour => "Cada hora",
        AssistantNotificationFrequency.Daily => "Una vez al día",
        _ => $"Cada {new AssistantNotificationSchedule(frequency, default).IntervalHours} horas"
    };

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void ShowAssistantMessage(string message)
    {
        AssistantMessageText.Text = message;
        AssistantMessageText.Visibility = Visibility.Visible;
    }

    private static string DisplayState(AssistantHostState state) => state switch
    {
        AssistantHostState.Running => "activo",
        AssistantHostState.Remote => "en el servidor de la nube",
        AssistantHostState.Disabled => "desactivado",
        AssistantHostState.MissingCredentials => "faltan credenciales",
        AssistantHostState.Error => "con error",
        _ => "detenido"
    };
}
