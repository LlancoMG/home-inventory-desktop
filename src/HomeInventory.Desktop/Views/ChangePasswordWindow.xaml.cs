using System.Windows;
using HomeInventory.Desktop.Services;

namespace HomeInventory.Desktop.Views;

public partial class ChangePasswordWindow : Window
{
    private readonly SessionService _session;

    public ChangePasswordWindow(SessionService session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        InitializeComponent();
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        if (string.IsNullOrEmpty(CurrentPasswordBox.Password))
        {
            ShowError("Ingresa tu contraseña actual.");
            return;
        }

        if (string.IsNullOrEmpty(NewPasswordBox.Password))
        {
            ShowError("Ingresa la nueva contraseña.");
            return;
        }

        if (!string.Equals(NewPasswordBox.Password, ConfirmPasswordBox.Password, StringComparison.Ordinal))
        {
            ShowError("Las contraseñas nuevas no coinciden.");
            ConfirmPasswordBox.SelectAll();
            ConfirmPasswordBox.Focus();
            return;
        }

        SetBusy(true);
        var result = await _session.ChangePasswordAsync(
            CurrentPasswordBox.Password,
            NewPasswordBox.Password);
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
        CurrentPasswordBox.IsEnabled = !is_busy;
        NewPasswordBox.IsEnabled = !is_busy;
        ConfirmPasswordBox.IsEnabled = !is_busy;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
