using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HomeInventory.Desktop.Services;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Panel desplegable de la cuenta: muestra el usuario conectado y permite
/// cambiar la contraseña sin abrir otra ventana.
/// </summary>
public partial class AccountPanel : UserControl, IPanelContent
{
    private readonly SessionService _session;
    private readonly Action? _logout;

    public AccountPanel(SessionService session, Action? logout = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logout = logout;
        InitializeComponent();
        LogoutButton.Visibility = logout is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnLogoutClick(object sender, RoutedEventArgs e)
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
        _logout?.Invoke();
    }

    public event EventHandler? CloseRequested;

    /// <summary>La contraseña se cambió correctamente.</summary>
    public bool PasswordChanged { get; private set; }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        CurrentPasswordBox.Focus();
        var members = await _session.GetMembersAsync();
        var household = await _session.GetHouseholdAsync();
        var member = members.IsSuccess
            ? members.Value!.FirstOrDefault(candidate => candidate.Id == _session.UserId)
            : null;
        var display_name = member?.DisplayName is { Length: > 0 } name ? name : "Cuenta";
        DisplayNameText.Text = display_name;
        InitialsText.Text = BuildInitials(display_name);
        var household_name = household.IsSuccess ? household.Value!.Name : string.Empty;
        AccountDetailText.Text = member is null
            ? household_name
            : string.IsNullOrWhiteSpace(household_name)
                ? $"@{member.Username}"
                : $"@{member.Username} · {household_name}";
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

        PasswordChanged = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnSaveClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    /// <summary>Iniciales para el avatar: primera letra de las dos primeras palabras.</summary>
    public static string BuildInitials(string display_name)
    {
        var initials = string.Concat(display_name
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(2)
            .Select(word => char.ToUpperInvariant(word[0])));
        // Sin nombre el avatar no queda vacío.
        return initials.Length == 0 ? "?" : initials;
    }

    private void SetBusy(bool is_busy)
    {
        CurrentPasswordBox.IsEnabled = !is_busy;
        NewPasswordBox.IsEnabled = !is_busy;
        ConfirmPasswordBox.IsEnabled = !is_busy;
        SaveButton.IsEnabled = !is_busy;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
