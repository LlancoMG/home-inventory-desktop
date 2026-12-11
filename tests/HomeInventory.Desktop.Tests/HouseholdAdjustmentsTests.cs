using System.IO;
using System.Windows;
using System.Windows.Controls;
using HomeInventory.Desktop.Data;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.Views;
using HomeInventory.Infrastructure.Assistant;
using HomeInventory.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Ajustes pedidos sobre T-15.04: eliminar hogares, sin artículos de prueba,
/// bot por hogar, reinicio ordenado, cerrar sesión y pestañas.
/// </summary>
public sealed class HouseholdAdjustmentsTests
{
    private const string password = "clave1234";

    [Fact]
    public async Task DeleteAsync_OtherHousehold_HidesItWithoutChangingTheActiveOne()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var households = await SignInAdministratorAsync(context);
        var first_id = context.Database.HouseholdId;
        var beach = (await households.CreateAsync("Casa de playa")).Value!;

        var deleted = await households.DeleteAsync(beach.Id);

        Assert.True(deleted.IsSuccess, deleted.Error?.Message);
        Assert.False(deleted.Value);
        Assert.Equal(first_id, context.Database.HouseholdId);
        Assert.Single(await households.ListAllAsync());
        await using var db_context = context.Database.CreateContextForHousehold(beach.Id);
        var stored = await db_context.Households.IgnoreQueryFilters().SingleAsync(household => household.Id == beach.Id);
        Assert.NotNull(stored.DeletedAtUtc);
        Assert.True(await db_context.AuditEntries.AnyAsync(entry => entry.EntityId == beach.Id));
    }

    [Fact]
    public async Task DeleteAsync_ActiveHousehold_SwitchesToAnotherAndAsksForRestart()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var households = await SignInAdministratorAsync(context);
        var first_id = context.Database.HouseholdId;
        await households.CreateAsync("Casa de playa");

        var deleted = await households.DeleteAsync(first_id);

        Assert.True(deleted.IsSuccess, deleted.Error?.Message);
        Assert.True(deleted.Value);
        Assert.NotEqual(first_id, context.Database.HouseholdId);
    }

    [Fact]
    public async Task DeleteAsync_LastHousehold_IsRejected()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var households = await SignInAdministratorAsync(context);

        var deleted = await households.DeleteAsync(context.Database.HouseholdId);

        Assert.True(deleted.IsFailure);
        Assert.Equal("Household.LastOne", deleted.Error!.Code);
    }

    [Fact]
    public async Task DeleteAsync_WithoutAdministratorRoleInThatHousehold_IsRejected()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var households = await SignInAdministratorAsync(context);
        var beach = (await households.CreateAsync("Casa de playa")).Value!;
        await using (var db_context = context.Database.CreateContextForHousehold(beach.Id))
        {
            var account = await db_context.UserAccounts.SingleAsync();
            account.ChangeRole(HomeInventory.Domain.Users.UserRole.Editor, DateTimeOffset.UtcNow);
            await db_context.SaveChangesAsync();
        }

        var deleted = await households.DeleteAsync(beach.Id);

        Assert.True(deleted.IsFailure);
        Assert.Equal("Household.AdministratorRequired", deleted.Error!.Code);
        Assert.Equal(2, (await households.ListAllAsync()).Count);
    }

    [Fact]
    public async Task Initialize_WithRememberedHouseholdDeleted_OpensTheOldestActiveOne()
    {
        var context = await DesktopTestContext.CreateAsync();
        await using (context)
        {
            var households = await SignInAdministratorAsync(context);
            var first_id = context.Database.HouseholdId;
            var beach = (await households.CreateAsync("Casa de playa")).Value!;
            Assert.True((await households.SwitchToAsync(beach.Id)).IsSuccess);
            await using (var db_context = context.Database.CreateContextForHousehold(beach.Id))
            {
                var household = await db_context.Households.SingleAsync();
                household.Delete(DateTimeOffset.UtcNow);
                await db_context.SaveChangesAsync();
            }

            context.Database.ClearPool();
            var reopened = await InventoryDatabase.InitializeAsync(context.DataDirectory);

            Assert.Equal(first_id, reopened.HouseholdId);
            reopened.ClearPool();
        }
    }

    [Fact]
    public async Task Initialize_ByDefault_NeverCreatesSampleItems()
    {
        var data_directory = Path.Combine(Path.GetTempPath(), "home-inventory-desktop-tests", Guid.NewGuid().ToString("N"));
        var database = await InventoryDatabase.InitializeAsync(data_directory);
        try
        {
            await using var db_context = database.CreateContext();
            Assert.False(await db_context.Spaces.AnyAsync());
            Assert.False(await db_context.Items.AnyAsync());
            Assert.True(await db_context.Categories.AnyAsync());
        }
        finally
        {
            database.ClearPool();
        }
    }

    [Fact]
    public async Task NewHousehold_AfterRestart_HasNoSampleItems()
    {
        var context = await DesktopTestContext.CreateAsync();
        await using (context)
        {
            var households = await SignInAdministratorAsync(context);
            var beach = (await households.CreateAsync("Casa de playa")).Value!;
            Assert.True((await households.SwitchToAsync(beach.Id)).IsSuccess);
            context.Database.ClearPool();

            var reopened = await InventoryDatabase.InitializeAsync(context.DataDirectory);

            await using var db_context = reopened.CreateContext();
            Assert.Equal(beach.Id, reopened.HouseholdId);
            Assert.False(await db_context.Items.AnyAsync());
            Assert.False(await db_context.Spaces.AnyAsync());
            reopened.ClearPool();
        }
    }

    [Fact]
    public void AssistantSettingsPaths_LegacyNamesMatchTheStores()
    {
        Assert.Contains(DpapiAssistantSecretStore.telegram_file_name, AssistantSettingsPaths.LegacyFileNames);
        Assert.Contains(DpapiAssistantSecretStore.gemini_file_name, AssistantSettingsPaths.LegacyFileNames);
        Assert.Contains(JsonAssistantAccessStore.file_name, AssistantSettingsPaths.LegacyFileNames);
    }

    [Fact]
    public void MoveLegacyFiles_MovesOnlyWhatTheHouseholdDoesNotHave()
    {
        var data_directory = Path.Combine(Path.GetTempPath(), "home-inventory-desktop-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data_directory);
        var household_id = Guid.CreateVersion7();
        File.WriteAllText(Path.Combine(data_directory, JsonAssistantAccessStore.file_name), "viejo");
        File.WriteAllText(Path.Combine(data_directory, FileAssistantAuditLog.file_name), "registro viejo");
        var household_directory = AssistantSettingsPaths.ForHousehold(data_directory, household_id);
        File.WriteAllText(Path.Combine(household_directory, FileAssistantAuditLog.file_name), "registro del hogar");

        var moved = AssistantSettingsPaths.MoveLegacyFiles(data_directory, household_id);

        Assert.Equal(1, moved);
        Assert.Equal("viejo", File.ReadAllText(Path.Combine(household_directory, JsonAssistantAccessStore.file_name)));
        Assert.Equal("registro del hogar", File.ReadAllText(Path.Combine(household_directory, FileAssistantAuditLog.file_name)));
        Assert.True(File.Exists(Path.Combine(data_directory, FileAssistantAuditLog.file_name)));
        Assert.Equal(0, AssistantSettingsPaths.MoveLegacyFiles(Path.Combine(data_directory, "vacia"), household_id));
    }

    [Fact]
    public async Task EachHousehold_HasItsOwnAssistantSettings()
    {
        var context = await DesktopTestContext.CreateAsync();
        await using (context)
        {
            // Los ajustes de la versión anterior pasan al hogar original al abrir.
            File.WriteAllText(Path.Combine(context.DataDirectory, JsonAssistantAccessStore.file_name), "{}");
            var households = await SignInAdministratorAsync(context);
            var first_id = context.Database.HouseholdId;
            var beach = (await households.CreateAsync("Casa de playa")).Value!;
            context.Database.ClearPool();
            var reopened = await InventoryDatabase.InitializeAsync(context.DataDirectory);

            var first_directory = reopened.AssistantDirectory;
            Assert.True(File.Exists(Path.Combine(first_directory, JsonAssistantAccessStore.file_name)));
            Assert.False(File.Exists(Path.Combine(context.DataDirectory, JsonAssistantAccessStore.file_name)));

            reopened.SwitchHousehold(beach.Id);
            Assert.NotEqual(first_directory, reopened.AssistantDirectory);
            Assert.Contains(beach.Id.ToString("D"), reopened.AssistantDirectory);
            Assert.False(File.Exists(Path.Combine(reopened.AssistantDirectory, JsonAssistantAccessStore.file_name)));
            Assert.Contains(first_id.ToString("D"), first_directory);
            reopened.ClearPool();
        }
    }

    [Fact]
    public void Restart_UsesTheOrderlyRestartWhenTheAppRegisteredOne()
    {
        var restarted = 0;
        AppRestart.OrderlyRestart = () => restarted++;
        try
        {
            AppRestart.Restart();
        }
        finally
        {
            AppRestart.OrderlyRestart = null;
        }

        Assert.Equal(1, restarted);
    }

    [Fact]
    public async Task AccountPanel_LogoutButton_ClosesThePanelAndLogsOut()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", null, password);

        SecurityPanelTests.RunOnSta(() =>
        {
            var without_logout = new AccountPanel(session);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)without_logout.FindName("LogoutButton")).Visibility);

            var logged_out = 0;
            var closed = 0;
            var panel = new AccountPanel(session, () => logged_out++);
            panel.CloseRequested += (_, _) => closed++;
            Assert.Equal(Visibility.Visible, ((FrameworkElement)panel.FindName("LogoutButton")).Visibility);

            SecurityPanelTests.Click(panel, "LogoutButton");

            Assert.Equal(1, logged_out);
            Assert.Equal(1, closed);
        });
    }

    [Fact]
    public void CloseChoiceWindow_StartsWithoutAChoice()
    {
        SecurityPanelTests.RunOnSta(() =>
        {
            var window = new CloseChoiceWindow();
            Assert.Equal(CloseChoice.Cancel, window.Choice);
            Assert.NotNull(window.FindName("BackgroundButton"));
            Assert.NotNull(window.FindName("LogoutButton"));
            Assert.NotNull(window.FindName("ExitButton"));
            window.Close();
        });
    }

    [Fact]
    public async Task SecurityPanel_Tabs_ShowDataFirstAndHideEmptyOnes()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var households = await SignInAdministratorAsync(context);
        var security = new SecurityService(context.Database);

        SecurityPanelTests.RunOnSta(() =>
        {
            var plain = new SecurityPanel(security, new FakeDialogService(), () => null, () => { });
            Assert.Equal(Visibility.Collapsed, ((TabItem)plain.FindName("DataTab")).Visibility);
            Assert.Same(plain.FindName("BackupTab"), ((TabControl)plain.FindName("SectionTabs")).SelectedItem);

            var with_households = new SecurityPanel(security, new FakeDialogService(), () => null, () => { }, households: households);
            Assert.Equal(Visibility.Visible, ((TabItem)with_households.FindName("DataTab")).Visibility);
            Assert.Same(with_households.FindName("DataTab"), ((TabControl)with_households.FindName("SectionTabs")).SelectedItem);
        });
    }

    private static async Task<HouseholdSwitchService> SignInAdministratorAsync(DesktopTestContext context)
    {
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        var registered = await session.RegisterAsync("ana", "Ana", password);
        Assert.True(registered.IsSuccess, registered.Error?.Message);
        return new HouseholdSwitchService(context.Database, session);
    }
}
