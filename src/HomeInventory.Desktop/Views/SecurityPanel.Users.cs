using System.Windows;
using HomeInventory.Application.Households;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Users;

namespace HomeInventory.Desktop.Views;

/// <summary>Fila de la lista de cuentas con su rol.</summary>
public sealed record MemberRow(HouseholdMemberDto Member, string DisplayName, string Detail)
{
    public static MemberRow From(HouseholdMemberDto member, Guid current_user_id) => new(
        member,
        member.Id == current_user_id ? $"{member.DisplayName} (tú)" : member.DisplayName,
        $"@{member.Username} · {RolePolicy.DisplayName(member.Role)}"
            + (member.IsLockedOut ? " · bloqueada" : string.Empty));
}

/// <summary>Opción del selector de rol.</summary>
public sealed record RoleOption(UserRole Value, string Label);

public partial class SecurityPanel
{
    public async Task RefreshMembersAsync()
    {
        if (_session is null)
        {
            UsersSection.Visibility = Visibility.Collapsed;
            return;
        }

        UsersSection.Visibility = Visibility.Visible;
        if (RoleBox.ItemsSource is null)
        {
            RoleBox.ItemsSource = Enum.GetValues<UserRole>()
                .Select(role => new RoleOption(role, RolePolicy.DisplayName(role)))
                .ToList();
            RoleBox.SelectedValue = UserRole.Editor;
        }

        if (NewRoleBox.ItemsSource is null)
        {
            NewRoleBox.ItemsSource = Enum.GetValues<UserRole>()
                .Select(role => new RoleOption(role, RolePolicy.DisplayName(role)))
                .ToList();
            NewRoleBox.SelectedValue = UserRole.ReadOnly;
        }

        var members = await _session.GetMembersAsync();
        if (members.IsFailure)
        {
            ShowError(members.Error!.Message);
            return;
        }

        var selected_id = (MembersList.SelectedItem as MemberRow)?.Member.Id;
        var rows = members.Value!.Select(member => MemberRow.From(member, _session.UserId)).ToList();
        MembersList.ItemsSource = rows;
        MembersList.SelectedItem = rows.FirstOrDefault(row => row.Member.Id == selected_id) ?? rows.FirstOrDefault();
    }

    private async void OnCreateAccountClick(object sender, RoutedEventArgs e) => await CreateAccountAsync();

    /// <summary>Crea la cuenta del formulario «Nueva cuenta» y la deja seleccionada en la lista.</summary>
    public async Task CreateAccountAsync()
    {
        ClearMessages();
        if (_session is null || NewRoleBox.SelectedValue is not UserRole role)
        {
            return;
        }

        if (NewPasswordBox.Password != NewPasswordConfirmBox.Password)
        {
            ShowError("Las contraseñas no coinciden.");
            return;
        }

        var display_name = string.IsNullOrWhiteSpace(NewDisplayNameBox.Text) ? null : NewDisplayNameBox.Text.Trim();
        var result = await _session.CreateAccountAsync(NewUsernameBox.Text.Trim(), display_name, NewPasswordBox.Password, role);
        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
            return;
        }

        var account = result.Value!;
        NewUsernameBox.Clear();
        NewDisplayNameBox.Clear();
        NewPasswordBox.Clear();
        NewPasswordConfirmBox.Clear();
        ShowMessage($"Cuenta «{account.Username}» creada como {RolePolicy.DisplayName(account.Role)}. Ya puede iniciar sesión con su usuario y contraseña.");
        await RefreshMembersAsync();
        if (MembersList.ItemsSource is IEnumerable<MemberRow> rows)
        {
            MembersList.SelectedItem = rows.FirstOrDefault(row => row.Member.Id == account.Id);
        }
    }

    private async void OnChangeRoleClick(object sender, RoutedEventArgs e) => await ChangeSelectedRoleAsync();

    public async Task ChangeSelectedRoleAsync()
    {
        ClearMessages();
        if (_session is null || MembersList.SelectedItem is not MemberRow row || RoleBox.SelectedValue is not UserRole role)
        {
            return;
        }

        var result = await _session.ChangeRoleAsync(row.Member.Id, role);
        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
            return;
        }

        ShowMessage($"{row.Member.DisplayName} ahora es {RolePolicy.DisplayName(role)}.");
        await RefreshMembersAsync();
    }

    // Carga el perfil de la cuenta elegida; la propia contraseña no se restablece desde aquí.
    private void OnMemberSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var row = MembersList.SelectedItem as MemberRow;
        var is_own_account = row is not null && _session is not null && row.Member.Id == _session.UserId;
        EditDisplayNameBox.Text = row?.Member.DisplayName ?? string.Empty;
        ResetPasswordBox.Clear();
        ResetPasswordConfirmBox.Clear();
        ResetPasswordBox.IsEnabled = !is_own_account;
        ResetPasswordConfirmBox.IsEnabled = !is_own_account;
        OwnPasswordHintText.Visibility = is_own_account ? Visibility.Visible : Visibility.Collapsed;
        SaveProfileButton.IsEnabled = row is not null;
    }

    private async void OnSaveProfileClick(object sender, RoutedEventArgs e) => await SaveSelectedProfileAsync();

    /// <summary>
    /// Guarda el nombre visible y, si se escribió, la contraseña nueva de la
    /// cuenta seleccionada (solo administradores).
    /// </summary>
    public async Task SaveSelectedProfileAsync()
    {
        ClearMessages();
        if (_session is null || MembersList.SelectedItem is not MemberRow row)
        {
            return;
        }

        if (ResetPasswordBox.Password != ResetPasswordConfirmBox.Password)
        {
            ShowError("Las contraseñas no coinciden.");
            return;
        }

        var new_password = string.IsNullOrEmpty(ResetPasswordBox.Password) ? null : ResetPasswordBox.Password;
        var result = await _session.UpdateProfileAsync(row.Member.Id, EditDisplayNameBox.Text, new_password);
        if (result.IsFailure)
        {
            ShowError(result.Error!.Message);
            return;
        }

        ShowMessage(new_password is null
            ? $"Perfil de «{result.Value!.Username}» guardado."
            : $"Perfil de «{result.Value!.Username}» guardado. Ya puede entrar con la contraseña nueva.");
        await RefreshMembersAsync();
    }
}
