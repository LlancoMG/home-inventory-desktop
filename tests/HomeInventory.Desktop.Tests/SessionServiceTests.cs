using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class SessionServiceTests
{
    [Fact]
    public async Task RegisterAndLogin_ManageSessionState()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());

        Assert.False(await session.HasAccountsAsync());

        var register_result = await session.RegisterAsync("ana", "Ana", "Password1");

        Assert.True(register_result.IsSuccess, register_result.Error?.Message);
        Assert.True(session.IsAuthenticated);
        Assert.Equal(register_result.Value!.Id, session.UserId);
        Assert.Equal(context.Database.HouseholdId, session.HouseholdId);
        Assert.True(await session.HasAccountsAsync());

        session.Logout();
        Assert.False(session.IsAuthenticated);
        Assert.Equal(Guid.Empty, session.UserId);

        var login_result = await session.LoginAsync("ANA", "Password1");

        Assert.True(login_result.IsSuccess, login_result.Error?.Message);
        Assert.True(session.IsAuthenticated);
        Assert.Equal(register_result.Value.Id, session.UserId);
    }

    [Fact]
    public async Task Login_WithWrongPassword_DoesNotOpenSession()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", "Ana", "Password1");
        session.Logout();

        var result = await session.LoginAsync("ana", "WrongPassword1");

        Assert.False(result.IsSuccess);
        Assert.Equal("User.InvalidCredentials", result.Error!.Code);
        Assert.False(session.IsAuthenticated);
    }

    [Fact]
    public async Task ChangePassword_RequiresAnActiveSession()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());

        var result = await session.ChangePasswordAsync("Password1", "NewPassword2");

        Assert.False(result.IsSuccess);
        Assert.Equal("User.NotAuthenticated", result.Error!.Code);
    }

    [Fact]
    public async Task ChangePassword_AllowsLoginWithNewPassword()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", "Ana", "Password1");

        var change_result = await session.ChangePasswordAsync("Password1", "NewPassword2");

        Assert.True(change_result.IsSuccess, change_result.Error?.Message);
        session.Logout();

        var old_login = await session.LoginAsync("ana", "Password1");
        Assert.False(old_login.IsSuccess);
        var new_login = await session.LoginAsync("ana", "NewPassword2");
        Assert.True(new_login.IsSuccess, new_login.Error?.Message);
    }

    [Fact]
    public async Task InventoryService_StampsCurrentUserAuthorship()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", "Ana", "Password1");
        var service = new InventoryService(context.Database, session);

        var create_result = await service.CreateSpaceAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"));

        Assert.True(create_result.IsSuccess, create_result.Error?.Message);
        await using var db_context = context.Database.CreateContext();
        var space = await db_context.Spaces.SingleAsync(item => item.Id == create_result.Value);
        Assert.Equal(session.UserId, space.CreatedByUserId);
        Assert.Equal(session.UserId, space.UpdatedByUserId);
    }

    [Fact]
    public async Task GetHouseholdAndMembers_ReturnsCurrentData()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", "Ana", "Password1");

        var household = await session.GetHouseholdAsync();
        var members = await session.GetMembersAsync();

        Assert.True(household.IsSuccess);
        Assert.Equal(context.Database.HouseholdId, household.Value!.Id);
        Assert.Equal(5, household.Value.MaxAccounts);
        Assert.True(members.IsSuccess);
        Assert.Single(members.Value!);
        Assert.Equal("Ana", members.Value![0].DisplayName);
    }
}
