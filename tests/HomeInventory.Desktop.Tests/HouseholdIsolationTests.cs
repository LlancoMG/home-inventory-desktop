using System.IO;
using System.Windows;
using System.Windows.Controls;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.Views;
using HomeInventory.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Multihogar (T-15.04): varios hogares en la misma base, cambio de hogar y
/// aislamiento de los datos entre ellos (artículos, búsqueda, notificaciones,
/// auditoría y adjuntos).
/// </summary>
public sealed class HouseholdIsolationTests
{
    private const string password = "clave1234";

    [Fact]
    public async Task CreateAsync_AdministratorGetsEmptyHouseholdWithSameAccountAndSystemCategories()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var (session, households) = await SignInAdministratorAsync(context);
        var first_household_id = context.Database.HouseholdId;

        var created = await households.CreateAsync("  Casa de playa ");

        Assert.True(created.IsSuccess, created.Error?.Message);
        Assert.Equal("Casa de playa", created.Value!.Name);
        Assert.NotEqual(first_household_id, created.Value.Id);
        var mine = await households.ListForCurrentUserAsync();
        Assert.Equal(2, mine.Count);
        Assert.True(mine.Single(household => household.Id == first_household_id).IsActive);

        await using var new_context = context.Database.CreateContextForHousehold(created.Value.Id);
        var account = await new_context.UserAccounts.SingleAsync();
        Assert.Equal("ana", account.Username);
        Assert.Equal(HomeInventory.Domain.Users.UserRole.Administrator, account.Role);
        Assert.True(await new_context.Categories.AnyAsync());
        Assert.False(await new_context.Spaces.AnyAsync());
        Assert.Equal(first_household_id, context.Database.HouseholdId);
        Assert.True(session.IsAuthenticated);
    }

    [Fact]
    public async Task CreateAsync_NonAdministrator_IsRejected()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        var households = new HouseholdSwitchService(context.Database, session);

        var created = await households.CreateAsync("Casa de playa");

        Assert.True(created.IsFailure);
        Assert.Equal("Household.AdministratorRequired", created.Error!.Code);
        Assert.Single(await households.ListAllAsync());
    }

    [Fact]
    public async Task CreateAsync_InvalidName_IsRejectedWithoutCreatingAnything()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var (_, households) = await SignInAdministratorAsync(context);

        var created = await households.CreateAsync("   ");

        Assert.True(created.IsFailure);
        Assert.Single(await households.ListAllAsync());
    }

    [Fact]
    public async Task SwitchedHousehold_SeesNoneOfTheOtherHouseholdsData()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var (_, households) = await SignInAdministratorAsync(context);
        var first_household_id = context.Database.HouseholdId;
        var home_id = await context.CreateHomeAsync("Casa principal");
        var milk_id = await context.CreateItemAsync(home_id, "Leche descremada");
        var photo_path = Path.Combine(context.DataDirectory, "foto.jpg");
        await File.WriteAllBytesAsync(photo_path, CreateJpegBytes());
        Assert.True((await context.Service.AttachItemPhotoAsync(milk_id, photo_path)).IsSuccess);
        await context.CreateNotificationAsync("Queda poca leche");
        var beach = (await households.CreateAsync("Casa de playa")).Value!;

        var switched = await households.SwitchToAsync(beach.Id);

        Assert.True(switched.IsSuccess, switched.Error?.Message);
        Assert.Equal(beach.Id, context.Database.HouseholdId);
        var beach_session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        var login = await beach_session.LoginAsync("ana", password);
        Assert.True(login.IsSuccess, login.Error?.Message);
        Assert.Equal(beach.Id, login.Value!.HouseholdId);
        var beach_service = new InventoryService(context.Database, beach_session);

        Assert.Empty((await beach_service.ListItemsAsync()).Value!);
        Assert.Empty((await beach_service.GetSpaceTreeAsync()).Value!);
        Assert.Equal(0, (await beach_service.SearchAsync("leche")).Value!.TotalCount);
        Assert.Empty((await beach_service.GetNotificationsAsync()).Value!);
        Assert.NotEmpty((await beach_service.GetCategoriesAsync()).Value!);
        await using (var beach_context = context.Database.CreateContext())
        {
            Assert.False(await beach_context.Attachments.AnyAsync());
            Assert.False(await beach_context.AuditEntries.AnyAsync(entry => entry.EntityId == milk_id));
            Assert.False(await beach_context.Items.AnyAsync(item => item.Id == milk_id));
        }

        // Lo que se crea en el hogar nuevo tampoco aparece en el primero.
        var beach_home = await beach_service.CreateSpaceAsync(new HomeInventory.Application.Spaces.CreateSpaceCommand(
            HomeInventory.Domain.Spaces.SpaceType.Home, "Casa de playa", Width: 1000, Height: 300, Depth: 1000, Color: "#336699"));
        Assert.True(beach_home.IsSuccess, beach_home.Error?.Message);

        Assert.True((await households.SwitchToAsync(first_household_id)).IsSuccess);
        var first_service = new InventoryService(context.Database);
        var first_tree = (await first_service.GetSpaceTreeAsync()).Value!;
        Assert.Equal(home_id, Assert.Single(first_tree).Id);
        var found = (await first_service.SearchAsync("leche")).Value!;
        Assert.Equal(milk_id, Assert.Single(found.Results).ItemId);
        Assert.Single((await first_service.GetNotificationsAsync()).Value!);
    }

    [Fact]
    public async Task SwitchToAsync_HouseholdWithoutTheUsersAccount_IsRejected()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var (session, households) = await SignInAdministratorAsync(context);
        var first_household_id = context.Database.HouseholdId;
        var beach = (await households.CreateAsync("Casa de playa")).Value!;

        // Otra cuenta del primer hogar no pertenece al hogar nuevo.
        Assert.True((await session.RegisterAsync("beto", null, password)).IsSuccess);
        session.Logout();
        Assert.True((await session.LoginAsync("beto", password)).IsSuccess);

        var switched = await households.SwitchToAsync(beach.Id);

        Assert.True(switched.IsFailure);
        Assert.Equal(first_household_id, context.Database.HouseholdId);
        Assert.Single(await households.ListForCurrentUserAsync());
    }

    [Fact]
    public async Task SwitchHousehold_IsRememberedForTheNextStart()
    {
        var context = await DesktopTestContext.CreateAsync();
        Guid beach_id;
        await using (context)
        {
            var (_, households) = await SignInAdministratorAsync(context);
            beach_id = (await households.CreateAsync("Casa de playa")).Value!.Id;
            Assert.True((await households.SwitchToAsync(beach_id)).IsSuccess);
            context.Database.ClearPool();

            var reopened = await HomeInventory.Desktop.Data.InventoryDatabase.InitializeAsync(
                context.DataDirectory, seed_demo_data: false);
            Assert.Equal(beach_id, reopened.HouseholdId);
            Assert.Equal(2, (await new HouseholdSwitchService(reopened).ListAllAsync()).Count);
            reopened.ClearPool();
        }
    }

    [Fact]
    public async Task LoginWindow_ShowsHouseholdSelectorOnlyWithSeveralHouseholds()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var (session, households) = await SignInAdministratorAsync(context);

        BackupTests.RunOnStaWithDispatcher(async () =>
        {
            var single_window = new LoginWindow(session, new HouseholdSwitchService(context.Database));
            await single_window.LoadHouseholdsAsync();
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)single_window.FindName("HouseholdPanel")).Visibility);

            var beach = (await households.CreateAsync("Casa de playa")).Value!;
            session.Logout();

            var window = new LoginWindow(session, new HouseholdSwitchService(context.Database));
            await window.LoadHouseholdsAsync();
            Assert.Equal(Visibility.Visible, ((FrameworkElement)window.FindName("HouseholdPanel")).Visibility);
            var box = (ComboBox)window.FindName("HouseholdBox");
            Assert.Equal(2, box.Items.Count);
            Assert.True(Assert.IsType<HouseholdOption>(box.SelectedItem).IsActive);
            Assert.Contains(box.Items.Cast<HouseholdOption>(), household => household.Id == beach.Id);
        });
    }

    [Fact]
    public async Task SecurityPanel_WithHouseholds_ShowsSectionAndCreateOnlyForAdministrators()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var (session, households) = await SignInAdministratorAsync(context);
        var security = new SecurityService(context.Database);

        SecurityPanelTests.RunOnSta(() =>
        {
            var panel = new SecurityPanel(security, new FakeDialogService(), () => null, () => { }, session: session, households: households);
            var sections = (StackPanel)panel.FindName("SectionsPanel");
            var section = Assert.IsType<HouseholdsSection>(sections.Children[0]);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)section.FindName("CreatePanel")).Visibility);

            var reader_panel = new SecurityPanel(
                security,
                new FakeDialogService(),
                () => null,
                () => { },
                session: new SessionService(context.Database, new Pbkdf2PasswordHasher()),
                households: households);
            var reader_section = Assert.IsType<HouseholdsSection>(((StackPanel)reader_panel.FindName("SectionsPanel")).Children[0]);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)reader_section.FindName("CreatePanel")).Visibility);
        });
    }

    private static async Task<(SessionService Session, HouseholdSwitchService Households)> SignInAdministratorAsync(
        DesktopTestContext context)
    {
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        var registered = await session.RegisterAsync("ana", "Ana", password);
        Assert.True(registered.IsSuccess, registered.Error?.Message);
        Assert.True(session.IsAdministrator);
        return (session, new HouseholdSwitchService(context.Database, session));
    }

    private static byte[] CreateJpegBytes()
    {
        using var bitmap = new SKBitmap(64, 48);
        bitmap.Erase(SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }
}
