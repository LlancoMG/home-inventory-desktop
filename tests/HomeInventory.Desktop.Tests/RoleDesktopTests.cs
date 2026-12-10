using System.Windows.Controls;
using HomeInventory.Application.Spaces;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Desktop.Views;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Security;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class RoleDesktopTests
{
    [Fact]
    public async Task ReadOnlySession_CannotChangeInventoryButEditorCan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        var admin = (await session.RegisterAsync("ana", null, "clave1234")).Value!;
        var reader = (await session.RegisterAsync("lector", null, "clave1234")).Value!;
        Assert.Equal(UserRole.Administrator, admin.Role);
        Assert.Equal(UserRole.Editor, reader.Role);

        await session.LoginAsync("ana", "clave1234");
        Assert.True(session.IsAdministrator);
        Assert.True((await session.ChangeRoleAsync(reader.Id, UserRole.ReadOnly)).IsSuccess);

        await session.LoginAsync("lector", "clave1234");
        var service = new InventoryService(context.Database, session);
        Assert.Equal(UserRole.ReadOnly, service.CurrentRole);
        await Assert.ThrowsAsync<ForbiddenOperationException>(() => service.CreateSpaceAsync(
            new CreateSpaceCommand(SpaceType.Home, "Casa", Width: 100, Height: 100, Depth: 100, Color: "#224488")));
        Assert.True((await service.GetSpaceTreeAsync()).IsSuccess);

        var view_model = new MainViewModel(service, new FakeDialogService(), new FakeThemeService(), new FakeClock(), TimeSpan.Zero);
        Assert.True(view_model.IsReadOnlyAccount);
        Assert.False(view_model.CanManageSecurity);
    }

    [Fact]
    public async Task ChangeRoleAsync_OwnRole_UpdatesTheSession()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        var admin = (await session.RegisterAsync("ana", null, "clave1234")).Value!;
        var other = (await session.RegisterAsync("beto", null, "clave1234")).Value!;
        await session.LoginAsync("ana", "clave1234");
        await session.ChangeRoleAsync(other.Id, UserRole.Administrator);

        var result = await session.ChangeRoleAsync(admin.Id, UserRole.Editor);

        Assert.True(result.IsSuccess);
        Assert.Equal(UserRole.Editor, session.Role);
        Assert.False(session.IsAdministrator);
        session.Logout();
        Assert.Equal(UserRole.ReadOnly, session.Role);
    }

    [Fact]
    public async Task MainViewModel_AdministratorSession_OpensSecurityWithoutErrors()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        Assert.True(context.ViewModel.CanManageSecurity);
        Assert.False(context.ViewModel.IsReadOnlyAccount);

        context.ViewModel.OpenSecurityCommand.Execute(null);

        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task SecurityPanel_UsersSection_ListsAndChangesRoles()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", "Ana", "clave1234");
        var other = (await session.RegisterAsync("beto", "Beto", "clave1234")).Value!;
        await session.LoginAsync("ana", "clave1234");
        var security = new SecurityService(context.Database);

        BackupTests.RunOnStaWithDispatcher(async () =>
        {
            var panel = new SecurityPanel(security, new FakeDialogService(), () => null, () => { }, null, session);
            await panel.RefreshMembersAsync();
            var members = (ListBox)panel.FindName("MembersList");
            Assert.Equal(2, members.Items.Count);
            Assert.Contains(members.Items.Cast<MemberRow>(), row => row.DisplayName == "Ana (tú)");

            members.SelectedItem = members.Items.Cast<MemberRow>().Single(row => row.Member.Id == other.Id);
            ((ComboBox)panel.FindName("RoleBox")).SelectedValue = UserRole.ReadOnly;
            await panel.ChangeSelectedRoleAsync();
            Assert.Contains("Solo lectura", ((TextBlock)panel.FindName("MessageText")).Text);

            members.SelectedItem = members.Items.Cast<MemberRow>().Single(row => row.DisplayName == "Ana (tú)");
            ((ComboBox)panel.FindName("RoleBox")).SelectedValue = UserRole.Editor;
            await panel.ChangeSelectedRoleAsync();
            Assert.Contains("al menos un administrador", ((TextBlock)panel.FindName("ErrorText")).Text);
        });
    }

    [Fact]
    public async Task SecurityPanel_CreatesAReadOnlyAccountThatCanLogIn()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        var admin = (await session.RegisterAsync("ana", "Ana", "clave1234")).Value!;
        await session.LoginAsync("ana", "clave1234");
        var security = new SecurityService(context.Database);

        BackupTests.RunOnStaWithDispatcher(async () =>
        {
            var panel = new SecurityPanel(security, new FakeDialogService(), () => null, () => { }, null, session);
            await panel.RefreshMembersAsync();
            Assert.Equal(UserRole.ReadOnly, ((ComboBox)panel.FindName("NewRoleBox")).SelectedValue);

            ((TextBox)panel.FindName("NewUsernameBox")).Text = "lector";
            ((TextBox)panel.FindName("NewDisplayNameBox")).Text = "Lector";
            ((PasswordBox)panel.FindName("NewPasswordBox")).Password = "clave1234";
            ((PasswordBox)panel.FindName("NewPasswordConfirmBox")).Password = "otra1234";
            await panel.CreateAccountAsync();
            Assert.Contains("no coinciden", ((TextBlock)panel.FindName("ErrorText")).Text);

            ((PasswordBox)panel.FindName("NewPasswordConfirmBox")).Password = "clave1234";
            await panel.CreateAccountAsync();
            Assert.Contains("Solo lectura", ((TextBlock)panel.FindName("MessageText")).Text);
            Assert.Equal(string.Empty, ((TextBox)panel.FindName("NewUsernameBox")).Text);
            var members = (ListBox)panel.FindName("MembersList");
            Assert.Equal(2, members.Items.Count);
            Assert.Equal("Lector", ((MemberRow)members.SelectedItem).DisplayName);
        });

        // La sesión del administrador no cambió; la persona entra luego con su cuenta limitada.
        Assert.Equal(admin.Id, session.UserId);
        var login = await session.LoginAsync("lector", "clave1234");
        Assert.True(login.IsSuccess);
        Assert.Equal(UserRole.ReadOnly, session.Role);
    }

    [Fact]
    public async Task CreateAccountAsync_RequiresAnAdministratorSession()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", null, "clave1234");
        await session.RegisterAsync("beto", null, "clave1234");

        await session.LoginAsync("beto", "clave1234");
        var as_editor = await session.CreateAccountAsync("carla", null, "clave1234", UserRole.Administrator);
        session.Logout();
        var without_session = await session.CreateAccountAsync("carla", null, "clave1234", UserRole.Editor);

        Assert.Equal(RolePolicy.AdministratorRequired, as_editor.Error);
        Assert.True(without_session.IsFailure);
    }

    [Fact]
    public async Task SecurityPanel_WithoutSession_HidesUsersSection()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var security = new SecurityService(context.Database);

        BackupTests.RunOnStaWithDispatcher(async () =>
        {
            var panel = new SecurityPanel(security, new FakeDialogService(), () => null, () => { });
            await panel.RefreshMembersAsync();
            Assert.Equal(System.Windows.Visibility.Collapsed, ((Border)panel.FindName("UsersSection")).Visibility);
        });
    }
}
