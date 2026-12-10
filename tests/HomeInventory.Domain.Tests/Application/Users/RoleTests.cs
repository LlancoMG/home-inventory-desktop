using HomeInventory.Application.Common;
using HomeInventory.Application.Households;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Users;

public sealed class RoleTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly RoleTestClock _clock = new();

    public RoleTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;

        using var db_context = CreateContext();
        db_context.Database.EnsureCreated();
        db_context.Households.Add(Household.Create(_household_id, "Mi hogar").Value!);
        db_context.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void UserAccount_CreateAndChangeRole_ValidatesRole()
    {
        var user = UserAccount.Create(_household_id, "ana", null, "hash", _clock.UtcNow).Value!;
        Assert.Equal(UserRole.Editor, user.Role);

        Assert.True(user.ChangeRole(UserRole.ReadOnly, _clock.UtcNow).IsSuccess);
        Assert.Equal(UserRole.ReadOnly, user.Role);
        Assert.False(user.ChangeRole((UserRole)99, _clock.UtcNow).IsSuccess);
        Assert.False(UserAccount.Create(_household_id, "beto", null, "hash", _clock.UtcNow, (UserRole)99).IsSuccess);
    }

    [Theory]
    [InlineData(UserRole.Administrator, true, true)]
    [InlineData(UserRole.Editor, true, false)]
    [InlineData(UserRole.ReadOnly, false, false)]
    public void RolePolicy_GrantsByRole(UserRole role, bool can_edit, bool can_manage)
    {
        Assert.Equal(can_edit, RolePolicy.CanEditInventory(role));
        Assert.Equal(can_manage, RolePolicy.CanManageHousehold(role));
        Assert.Equal(can_edit, RolePolicy.CanWrite(role, typeof(Category)));
        Assert.True(RolePolicy.CanWrite(role, typeof(UserPreference)));
        Assert.True(RolePolicy.CanWrite(role, typeof(Notification)));
        Assert.False(string.IsNullOrWhiteSpace(RolePolicy.DisplayName(role)));
    }

    [Fact]
    public async Task RegisterUser_FirstAccountIsAdministratorAndNextIsEditor()
    {
        var current_user = new CurrentUser(Guid.Empty, _household_id);
        await using var db_context = CreateContext();
        var handler = new RegisterUserHandler(db_context, current_user, new PlainPasswordHasher(), _clock);

        var first = await handler.HandleAsync(new RegisterUserCommand("ana", null, "clave1234"));
        var second = await handler.HandleAsync(new RegisterUserCommand("beto", null, "clave1234"));

        Assert.Equal(UserRole.Administrator, first.Value!.Role);
        Assert.Equal(UserRole.Editor, second.Value!.Role);
    }

    [Fact]
    public async Task RegisterUser_WithRole_OnlyAnAdministratorChoosesIt()
    {
        var admin_id = await AddUserAsync("ana", UserRole.Administrator);
        await using var db_context = CreateContext(admin_id);
        var as_admin = new RegisterUserHandler(db_context, new CurrentUser(admin_id, _household_id, UserRole.Administrator), new PlainPasswordHasher(), _clock);
        var as_editor = new RegisterUserHandler(db_context, new CurrentUser(admin_id, _household_id, UserRole.Editor), new PlainPasswordHasher(), _clock);

        var reader = await as_admin.HandleAsync(new RegisterUserCommand("lector", "Lector", "clave1234", UserRole.ReadOnly));
        var denied = await as_editor.HandleAsync(new RegisterUserCommand("otro", null, "clave1234", UserRole.Administrator));

        Assert.Equal(UserRole.ReadOnly, reader.Value!.Role);
        Assert.Equal(RolePolicy.AdministratorRequired, denied.Error);
        Assert.False(await db_context.UserAccounts.AnyAsync(user => user.Username == "otro"));
    }

    [Fact]
    public async Task ChangeUserRole_AdministratorChangesOthersButKeepsOneAdministrator()
    {
        var admin = await AddUserAsync("ana", UserRole.Administrator);
        var editor = await AddUserAsync("beto", UserRole.Editor);
        await using var db_context = CreateContext(admin);
        var handler = new ChangeUserRoleHandler(db_context, new CurrentUser(admin, _household_id, UserRole.Administrator), _clock);

        var demoted = await handler.HandleAsync(new ChangeUserRoleCommand(editor, UserRole.ReadOnly));
        var last_admin = await handler.HandleAsync(new ChangeUserRoleCommand(admin, UserRole.Editor));
        var missing = await handler.HandleAsync(new ChangeUserRoleCommand(Guid.NewGuid(), UserRole.Editor));
        var invalid = await handler.HandleAsync(new ChangeUserRoleCommand(editor, (UserRole)42));
        var promoted = await handler.HandleAsync(new ChangeUserRoleCommand(editor, UserRole.Administrator));
        var now_allowed = await handler.HandleAsync(new ChangeUserRoleCommand(admin, UserRole.Editor));

        Assert.Equal(UserRole.ReadOnly, demoted.Value!.Role);
        Assert.Equal(ChangeUserRoleHandler.LastAdministrator.Code, last_admin.Error!.Code);
        Assert.Equal(UserErrors.NotFound.Code, missing.Error!.Code);
        Assert.False(invalid.IsSuccess);
        Assert.True(promoted.IsSuccess);
        Assert.True(now_allowed.IsSuccess);
    }

    [Theory]
    [InlineData(UserRole.Editor)]
    [InlineData(UserRole.ReadOnly)]
    public async Task ChangeUserRoleAndUpdateHousehold_RequireAdministrator(UserRole role)
    {
        var user = await AddUserAsync("carla", role);
        await using var db_context = CreateContext(user);
        var current_user = new CurrentUser(user, _household_id, role);

        var change = await new ChangeUserRoleHandler(db_context, current_user, _clock)
            .HandleAsync(new ChangeUserRoleCommand(user, UserRole.Administrator));
        var update = await new UpdateHouseholdHandler(db_context, current_user, _clock)
            .HandleAsync(new UpdateHouseholdCommand("Otro", 5));

        Assert.Equal(RolePolicy.AdministratorRequired.Code, change.Error!.Code);
        Assert.Equal(RolePolicy.AdministratorRequired.Code, update.Error!.Code);
    }

    [Fact]
    public async Task SaveChanges_ReadOnlyAccount_CannotChangeInventoryButKeepsPersonalData()
    {
        var reader = await AddUserAsync("lector", UserRole.ReadOnly);
        await using var db_context = CreateContext(reader);

        db_context.Categories.Add(Category.Create(_household_id, "Bloqueada", "box", "#336699", false, null).Value!);
        await Assert.ThrowsAsync<ForbiddenOperationException>(() => db_context.SaveChangesAsync());
        Assert.Throws<ForbiddenOperationException>(() => db_context.SaveChanges());
        db_context.ChangeTracker.Clear();

        db_context.UserPreferences.Add(UserPreference.Create(_household_id, reader).Value!);
        await db_context.SaveChangesAsync();
        Assert.Equal(1, await db_context.UserPreferences.CountAsync());
    }

    [Fact]
    public async Task SaveChanges_EditorOrUnknownUser_CanChangeInventory()
    {
        var editor = await AddUserAsync("editor", UserRole.Editor);
        await using (var db_context = CreateContext(editor))
        {
            db_context.Categories.Add(Category.Create(_household_id, "Permitida", "box", "#336699", false, null).Value!);
            await db_context.SaveChangesAsync();
        }

        await using (var db_context = CreateContext(Guid.NewGuid()))
        {
            db_context.Categories.Add(Category.Create(_household_id, "Local", "box", "#336699", false, null).Value!);
            db_context.SaveChanges();
        }

        await using var check_context = CreateContext();
        Assert.Equal(2, await check_context.Categories.CountAsync(category => category.Name == "Permitida" || category.Name == "Local"));
    }

    [Fact]
    public async Task ListHouseholdMembers_IncludesRole()
    {
        await AddUserAsync("ana", UserRole.Administrator);
        await using var db_context = CreateContext();

        var members = await new ListHouseholdMembersHandler(db_context, _clock).HandleAsync();

        Assert.Equal(UserRole.Administrator, members.Value!.Single().Role);
    }

    private AppDbContext CreateContext(Guid? user_id = null) => new(_options, _household_id, user_id);

    private async Task<Guid> AddUserAsync(string username, UserRole role)
    {
        await using var db_context = CreateContext();
        var user = UserAccount.Create(_household_id, username, null, "hash", _clock.UtcNow, role).Value!;
        db_context.UserAccounts.Add(user);
        await db_context.SaveChangesAsync();
        return user.Id;
    }

    private sealed class RoleTestClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class PlainPasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => "hash:" + password;

        public PasswordVerificationResult Verify(string password, string password_hash) =>
            password_hash == "hash:" + password ? PasswordVerificationResult.Success : PasswordVerificationResult.Failed;
    }
}
