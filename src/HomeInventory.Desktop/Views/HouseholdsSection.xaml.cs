using System.Windows;
using System.Windows.Controls;
using HomeInventory.Desktop.Services;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Sección «Hogares» del panel de seguridad (T-15.04). Lista los hogares donde la
/// cuenta de la sesión existe, deja cambiar a otro (reinicia la app) y, a un
/// administrador, crear uno nuevo. El trabajo lo hace <see cref="HouseholdSwitchService"/>.
/// </summary>
public partial class HouseholdsSection : UserControl
{
    private readonly HouseholdSwitchService _service;
    private readonly IDialogService _dialogs;
    private readonly Action _restart_application;

    public HouseholdsSection(
        HouseholdSwitchService service,
        IDialogService dialogs,
        Action restart_application,
        bool can_create)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _restart_application = restart_application ?? throw new ArgumentNullException(nameof(restart_application));
        InitializeComponent();
        CreatePanel.Visibility = can_create ? Visibility.Visible : Visibility.Collapsed;
        Loaded += async (_, _) => await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        var households = await _service.ListForCurrentUserAsync();
        HouseholdBox.ItemsSource = households;
        HouseholdBox.SelectedItem = households.FirstOrDefault(household => household.IsActive);
    }

    private void OnHouseholdSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        SwitchButton.IsEnabled = HouseholdBox.SelectedItem is HouseholdOption { IsActive: false };

    private async void OnCreateClick(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            ShowStatus("Escribe el nombre del hogar nuevo.", is_error: true);
            return;
        }

        CreateButton.IsEnabled = false;
        try
        {
            var created = await _service.CreateAsync(name);
            if (!created.IsSuccess)
            {
                ShowStatus(created.Error!.Message, is_error: true);
                return;
            }

            NameBox.Text = string.Empty;
            await RefreshAsync();
            HouseholdBox.SelectedItem = ((IEnumerable<HouseholdOption>)HouseholdBox.ItemsSource)
                .FirstOrDefault(household => household.Id == created.Value!.Id);
            ShowStatus(
                $"Hogar «{created.Value!.Name}» creado, vacío y con tu cuenta como administradora. Elige «Cambiar a este hogar» para entrar.",
                is_error: false);
        }
        finally
        {
            CreateButton.IsEnabled = true;
        }
    }

    private async void OnSwitchClick(object sender, RoutedEventArgs e)
    {
        if (HouseholdBox.SelectedItem is not HouseholdOption { IsActive: false } selected)
        {
            return;
        }

        if (!_dialogs.Confirm(
            "Cambiar de hogar",
            $"La app se reinicia y abre «{selected.Name}». Vuelves a iniciar sesión con la cuenta de ese hogar."))
        {
            return;
        }

        var result = await _service.SwitchToAsync(selected.Id);
        if (!result.IsSuccess)
        {
            ShowStatus(result.Error!.Message, is_error: true);
            return;
        }

        _restart_application();
    }

    private void ShowStatus(string message, bool is_error)
    {
        StatusText.Text = message;
        StatusText.Style = (Style)FindResource(is_error ? "ErrorText" : "SuccessText");
        StatusText.Visibility = Visibility.Visible;
    }
}
