using System.Windows;
using System.Windows.Controls;
using HomeInventory.Desktop.Services;

namespace HomeInventory.Desktop.Views;

public partial class RegisterWindow : Window
{
    public const string first_account_only_message =
        "Ya hay cuentas en esta PC. Pide a un administrador que te cree una desde «Cuentas y roles».";

    private readonly SessionService _session;

    public RegisterWindow(SessionService session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        InitializeComponent();
    }

    private async void OnCreateClick(object sender, RoutedEventArgs e) => await CreateFirstAccountAsync();

    /// <summary>Crea la primera cuenta del hogar con los datos del formulario.</summary>
    public async Task CreateFirstAccountAsync()
    {
        ErrorText.Visibility = Visibility.Collapsed;

        if (string.IsNullOrWhiteSpace(UsernameBox.Text))
        {
            ShowError("Ingresa un nombre de usuario.");
            return;
        }

        if (string.IsNullOrEmpty(PasswordBox.Password))
        {
            ShowError("Ingresa una contraseña.");
            return;
        }

        if (!string.Equals(PasswordBox.Password, ConfirmPasswordBox.Password, StringComparison.Ordinal))
        {
            ShowError("Las contraseñas no coinciden.");
            ConfirmPasswordBox.SelectAll();
            ConfirmPasswordBox.Focus();
            return;
        }

        SetBusy(true);
        // Esta ventana solo crea la primera cuenta; si mientras tanto ya existe
        // alguna, la siguiente la crea un administrador.
        if (await _session.HasAccountsAsync())
        {
            SetBusy(false);
            ShowError(first_account_only_message);
            return;
        }

        var result = await _session.RegisterAsync(
            UsernameBox.Text,
            DisplayNameBox.Text,
            PasswordBox.Password);
        SetBusy(false);

        if (!result.IsSuccess)
        {
            ShowError(result.Error!.Message);
            return;
        }

        DialogResult = true;
    }

    private void SetBusy(bool is_busy)
    {
        UsernameBox.IsEnabled = !is_busy;
        DisplayNameBox.IsEnabled = !is_busy;
        PasswordBox.IsEnabled = !is_busy;
        ConfirmPasswordBox.IsEnabled = !is_busy;
        PasswordTextBox.IsEnabled = !is_busy;
        ConfirmPasswordTextBox.IsEnabled = !is_busy;
        TogglePasswordButton.IsEnabled = !is_busy;
        ToggleConfirmPasswordButton.IsEnabled = !is_busy;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e) => SyncPassword(PasswordBox, PasswordTextBox);

    private void OnPasswordTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => SyncPassword(PasswordTextBox, PasswordBox);

    private void OnConfirmPasswordChanged(object sender, RoutedEventArgs e) => SyncPassword(ConfirmPasswordBox, ConfirmPasswordTextBox);

    private void OnConfirmPasswordTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => SyncPassword(ConfirmPasswordTextBox, ConfirmPasswordBox);

    private static void SyncPassword(object source, object target)
    {
        var source_text = source is PasswordBox password_box ? password_box.Password : ((System.Windows.Controls.TextBox)source).Text;
        if (target is PasswordBox target_password_box)
        {
            if (target_password_box.Password != source_text)
            {
                target_password_box.Password = source_text;
            }
        }
        else if (target is System.Windows.Controls.TextBox target_text_box
                 && target_text_box.Text != source_text)
        {
            target_text_box.Text = source_text;
        }
    }

    private void OnTogglePasswordClick(object sender, RoutedEventArgs e) =>
        TogglePassword(PasswordBox, PasswordTextBox, TogglePasswordButton);

    private void OnToggleConfirmPasswordClick(object sender, RoutedEventArgs e) =>
        TogglePassword(ConfirmPasswordBox, ConfirmPasswordTextBox, ToggleConfirmPasswordButton);

    private static void TogglePassword(PasswordBox password_box, System.Windows.Controls.TextBox text_box, Button toggle_button)
    {
        var show_password = password_box.Visibility == Visibility.Visible;
        password_box.Visibility = show_password ? Visibility.Collapsed : Visibility.Visible;
        text_box.Visibility = show_password ? Visibility.Visible : Visibility.Collapsed;
        toggle_button.SetValue(
            System.Windows.Automation.AutomationProperties.NameProperty,
            show_password ? "Ocultar contraseña" : "Mostrar contraseña");
    }
}
