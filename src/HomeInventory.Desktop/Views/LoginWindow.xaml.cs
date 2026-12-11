using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using HomeInventory.Desktop.Services;

namespace HomeInventory.Desktop.Views;

public partial class LoginWindow : Window
{
    private readonly SessionService _session;
    private readonly HouseholdSwitchService? _households;

    public LoginWindow(SessionService session, HouseholdSwitchService? households = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _households = households;
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UsernameBox.Focus();
        await LoadHouseholdsAsync();
        await RefreshRegistrationAsync();
    }

    /// <summary>Con más de un hogar en la instalación, deja elegir en cuál entrar (T-15.04).</summary>
    public async Task LoadHouseholdsAsync()
    {
        if (_households is null)
        {
            return;
        }

        var households = await _households.ListAllAsync();
        HouseholdPanel.Visibility = households.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        HouseholdBox.SelectionChanged -= OnHouseholdSelectionChanged;
        HouseholdBox.ItemsSource = households;
        HouseholdBox.SelectedItem = households.FirstOrDefault(household => household.IsActive);
        HouseholdBox.SelectionChanged += OnHouseholdSelectionChanged;
    }

    private async void OnHouseholdSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_households is null || HouseholdBox.SelectedItem is not HouseholdOption selected || selected.Id == _households.ActiveHouseholdId)
        {
            return;
        }

        ErrorText.Visibility = Visibility.Collapsed;
        StatusText.Visibility = Visibility.Collapsed;
        var result = await _households.SwitchToAsync(selected.Id);
        if (!result.IsSuccess)
        {
            ShowError(result.Error!.Message);
            return;
        }

        await RefreshRegistrationAsync();
    }

    /// <summary>
    /// Muestra «Crear cuenta» solo con la base vacía (primer uso). Si ya hay
    /// cuentas, las nuevas las crea un administrador desde «Cuentas y roles».
    /// </summary>
    public async Task RefreshRegistrationAsync()
    {
        var has_accounts = await _session.HasAccountsAsync();
        RegisterPanel.Visibility = has_accounts ? Visibility.Collapsed : Visibility.Visible;
        AskAdministratorText.Visibility = has_accounts ? Visibility.Visible : Visibility.Collapsed;
        if (!has_accounts)
        {
            StatusText.Text = "Todavía no hay cuentas. Crea la primera para empezar.";
            StatusText.Visibility = Visibility.Visible;
        }
    }

    private async void OnLoginClick(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        StatusText.Visibility = Visibility.Collapsed;

        if (string.IsNullOrWhiteSpace(UsernameBox.Text))
        {
            ShowError("Ingresa tu nombre de usuario.");
            return;
        }

        if (string.IsNullOrEmpty(PasswordBox.Password))
        {
            ShowError("Ingresa tu contraseña.");
            return;
        }

        SetBusy(true);
        var result = await _session.LoginAsync(UsernameBox.Text, PasswordBox.Password);
        SetBusy(false);

        if (!result.IsSuccess)
        {
            ShowError(result.Error!.Message);
            PasswordBox.SelectAll();
            PasswordBox.Focus();
            return;
        }

        DialogResult = true;
    }

    private void OnRegisterClick(object sender, RoutedEventArgs e)
    {
        var window = new RegisterWindow(_session)
        {
            Owner = this
        };

        if (window.ShowDialog() == true)
        {
            DialogResult = true;
        }
    }

    private void SetBusy(bool is_busy)
    {
        UsernameBox.IsEnabled = !is_busy;
        PasswordBox.IsEnabled = !is_busy;
        PasswordTextBox.IsEnabled = !is_busy;
        TogglePasswordButton.IsEnabled = !is_busy;
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (PasswordTextBox.Text != PasswordBox.Password)
        {
            PasswordTextBox.Text = PasswordBox.Password;
        }
    }

    private void OnPasswordTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (PasswordBox.Password != PasswordTextBox.Text)
        {
            PasswordBox.Password = PasswordTextBox.Text;
        }
    }

    private void OnTogglePasswordClick(object sender, RoutedEventArgs e)
    {
        var show_password = PasswordBox.Visibility == Visibility.Visible;
        PasswordBox.Visibility = show_password ? Visibility.Collapsed : Visibility.Visible;
        PasswordTextBox.Visibility = show_password ? Visibility.Visible : Visibility.Collapsed;
        TogglePasswordButton.SetValue(AutomationProperties.NameProperty, show_password ? "Ocultar contraseña" : "Mostrar contraseña");
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
