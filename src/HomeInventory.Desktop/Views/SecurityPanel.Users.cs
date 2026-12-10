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
        AuditSection.Visibility = _session is not null && _open_audit is not null ? Visibility.Visible : Visibility.Collapsed;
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

    private void OnOpenAuditClick(object sender, RoutedEventArgs e)
    {
        ClearMessages();
        _open_audit?.Invoke();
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
}
