using System.Windows;
using System.Windows.Controls;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.Views;
using HomeInventory.Domain.Audit;
using HomeInventory.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// El administrador edita el perfil de otra cuenta desde «Cuentas y roles» y el
/// inicio de sesión ofrece crear cuenta solo con la base vacía.
/// </summary>
public sealed class AccountProfileDesktopTests
{
    [Fact]
    public async Task UpdateProfileAsync_AdministratorResetsPasswordAndTheAccountLogsInWithIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        var admin = (await session.RegisterAsync("ana", "Ana", "clave1234")).Value!;
        var other = (await session.RegisterAsync("beto", "Beto", "clave1234")).Value!;
        await session.LoginAsync("ana", "clave1234");

        var result = await session.UpdateProfileAsync(other.Id, "Beto G.", "nueva5678");

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(admin.Id, session.UserId);
        Assert.True((await session.LoginAsync("beto", "nueva5678")).IsSuccess);
        Assert.True((await session.LoginAsync("beto", "clave1234")).IsFailure);

        await using var db_context = context.Database.CreateContext();
        var audit = await db_context.AuditEntries
            .Where(entry => entry.EntityId == other.Id && entry.Action == AuditAction.Updated)
            .ToListAsync();
        var profile_entry = Assert.Single(audit, entry => entry.Changes.Contains("PasswordHash", StringComparison.Ordinal));
        Assert.Equal(admin.Id, profile_entry.UserId);
        Assert.DoesNotContain("nueva5678", profile_entry.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateProfileAsync_WithoutSessionOrAsEditor_IsRejected()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        var admin = (await session.RegisterAsync("ana", null, "clave1234")).Value!;
        await session.RegisterAsync("beto", null, "clave1234");

        await session.LoginAsync("beto", "clave1234");
        var as_editor = await session.UpdateProfileAsync(admin.Id, null, "tomada1234");
        session.Logout();
        var without_session = await session.UpdateProfileAsync(admin.Id, null, "tomada1234");

        Assert.Equal(RolePolicy.AdministratorRequired, as_editor.Error);
        Assert.Equal(UserErrors.NotAuthenticated, without_session.Error);
        Assert.True((await session.LoginAsync("ana", "clave1234")).IsSuccess);
    }

    [Fact]
    public async Task SecurityPanel_EditsProfileOfSelectedAccount()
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
            var name_box = (TextBox)panel.FindName("EditDisplayNameBox");
            var password_box = (PasswordBox)panel.FindName("ResetPasswordBox");
            var confirm_box = (PasswordBox)panel.FindName("ResetPasswordConfirmBox");

            // La propia cuenta: se puede renombrar, pero la contraseña va por «Cambiar contraseña».
            members.SelectedItem = members.Items.Cast<MemberRow>().Single(row => row.DisplayName == "Ana (tú)");
            Assert.Equal("Ana", name_box.Text);
            Assert.False(password_box.IsEnabled);
            Assert.Equal(Visibility.Visible, ((TextBlock)panel.FindName("OwnPasswordHintText")).Visibility);

            members.SelectedItem = members.Items.Cast<MemberRow>().Single(row => row.Member.Id == other.Id);
            Assert.Equal("Beto", name_box.Text);
            Assert.True(password_box.IsEnabled);

            name_box.Text = "Beto Gómez";
            password_box.Password = "nueva5678";
            confirm_box.Password = "otra5678";
            await panel.SaveSelectedProfileAsync();
            Assert.Contains("no coinciden", ((TextBlock)panel.FindName("ErrorText")).Text);

            confirm_box.Password = "nueva5678";
            await panel.SaveSelectedProfileAsync();
            Assert.Contains("contraseña nueva", ((TextBlock)panel.FindName("MessageText")).Text);
            Assert.Equal("Beto Gómez", ((MemberRow)members.SelectedItem).DisplayName);
            Assert.Equal(string.Empty, password_box.Password);

            password_box.Password = "corta1";
            confirm_box.Password = "corta1";
            await panel.SaveSelectedProfileAsync();
            Assert.Contains("8 caracteres", ((TextBlock)panel.FindName("ErrorText")).Text);

            password_box.Password = string.Empty;
            confirm_box.Password = string.Empty;
            name_box.Text = "Beto";
            await panel.SaveSelectedProfileAsync();
            Assert.Equal("Perfil de «beto» guardado.", ((TextBlock)panel.FindName("MessageText")).Text);
        });

        Assert.True((await session.LoginAsync("beto", "nueva5678")).IsSuccess);
    }

    [Fact]
    public async Task LoginWindow_ShowsCreateAccountOnlyWithoutAccounts()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());

        BackupTests.RunOnStaWithDispatcher(async () =>
        {
            var empty_window = new LoginWindow(session);
            await empty_window.RefreshRegistrationAsync();
            Assert.Equal(Visibility.Visible, ((FrameworkElement)empty_window.FindName("RegisterPanel")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)empty_window.FindName("AskAdministratorText")).Visibility);
            Assert.Equal(Visibility.Visible, ((TextBlock)empty_window.FindName("StatusText")).Visibility);

            await session.RegisterAsync("ana", null, "clave1234");
            session.Logout();

            var window = new LoginWindow(session);
            await window.RefreshRegistrationAsync();
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)window.FindName("RegisterPanel")).Visibility);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)window.FindName("AskAdministratorText")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((TextBlock)window.FindName("StatusText")).Visibility);
        });
    }

    [Fact]
    public async Task RegisterWindow_WithExistingAccounts_DoesNotCreateAnother()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", null, "clave1234");
        session.Logout();

        BackupTests.RunOnStaWithDispatcher(async () =>
        {
            var window = new RegisterWindow(session);
            ((TextBox)window.FindName("UsernameBox")).Text = "intruso";
            ((PasswordBox)window.FindName("PasswordBox")).Password = "clave1234";
            ((PasswordBox)window.FindName("ConfirmPasswordBox")).Password = "clave1234";

            await window.CreateFirstAccountAsync();

            Assert.Equal(RegisterWindow.first_account_only_message, ((TextBlock)window.FindName("ErrorText")).Text);
        });

        Assert.False(session.IsAuthenticated);
        await using var db_context = context.Database.CreateContext();
        Assert.Equal(1, await db_context.UserAccounts.CountAsync());
    }
}
