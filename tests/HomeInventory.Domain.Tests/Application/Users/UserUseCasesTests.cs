using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Households;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Users;

public sealed class UserUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;
    private readonly FakePasswordHasher _password_hasher;

    public UserUseCasesTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();
        _db_context.Households.Add(Household.Create(_household_id, "Mi hogar").Value!);
        _db_context.SaveChanges();

        _current_user = new CurrentUser(_user_id, _household_id);
        _clock = new TestClock(new DateTimeOffset(2026, 10, 28, 12, 0, 0, TimeSpan.Zero));
        _password_hasher = new FakePasswordHasher();
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Register_NormalizesAndPersistsUser()
    {
        var handler = CreateRegisterHandler();

        var result = await handler.HandleAsync(new RegisterUserCommand("  Ana  ", "  Ana  ", "Password1"));

        Assert.True(result.IsSuccess);
        Assert.Equal(_household_id, result.Value!.HouseholdId);
        var stored = await _db_context.UserAccounts.SingleAsync();
        Assert.Equal("Ana", stored.Username);
        Assert.Equal("ANA", stored.NormalizedUsername);
        Assert.Equal("Ana", stored.DisplayName);
        Assert.Equal("fake:Password1", stored.PasswordHash);
        Assert.Equal(_clock.UtcNow, stored.PasswordChangedAtUtc);
    }

    [Fact]
    public async Task Register_DuplicateUsername_IsCaseInsensitive()
    {
        await RegisterAsync("ana");
        var handler = CreateRegisterHandler();

        var result = await handler.HandleAsync(new RegisterUserCommand("ANA", "Otra", "Password1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.UsernameAlreadyExists", result.Error!.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
    }

    [Theory]
    [InlineData("short1", "User.PasswordTooShort")]
    [InlineData("password", "User.PasswordTooWeak")]
    [InlineData("12345678", "User.PasswordTooWeak")]
    public async Task Register_RejectsWeakPassword(string password, string expected_code)
    {
        var handler = CreateRegisterHandler();

        var result = await handler.HandleAsync(new RegisterUserCommand("ana", "Ana", password));

        Assert.False(result.IsSuccess);
        Assert.Equal(expected_code, result.Error!.Code);
        Assert.Empty(await _db_context.UserAccounts.ToListAsync());
    }

    [Fact]
    public async Task Register_RejectsInvalidUsername()
    {
        var handler = CreateRegisterHandler();

        var result = await handler.HandleAsync(new RegisterUserCommand("ab", "Ana", "Password1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.UsernameTooShort", result.Error!.Code);
    }

    [Fact]
    public async Task Register_RejectsTooLongUsername()
    {
        var handler = CreateRegisterHandler();

        var result = await handler.HandleAsync(new RegisterUserCommand(new string('a', 101), "Ana", "Password1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.UsernameTooLong", result.Error!.Code);
    }

    [Fact]
    public async Task Register_RejectsEmptyPassword()
    {
        var handler = CreateRegisterHandler();

        var result = await handler.HandleAsync(new RegisterUserCommand("ana", "Ana", ""));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.PasswordRequired", result.Error!.Code);
    }

    [Fact]
    public async Task Register_RejectsTooLongPassword()
    {
        var handler = CreateRegisterHandler();

        var result = await handler.HandleAsync(new RegisterUserCommand("ana", "Ana", new string('a', 128) + "1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.PasswordTooLong", result.Error!.Code);
    }

    [Fact]
    public async Task Register_RejectsWhenAccountLimitReached()
    {
        var household = await _db_context.Households.SingleAsync();
        Assert.True(household.UpdateSettings("Mi hogar", 2, _clock.UtcNow).IsSuccess);
        await _db_context.SaveChangesAsync();
        await RegisterAsync("ana");
        await RegisterAsync("beto");

        var result = await CreateRegisterHandler()
            .HandleAsync(new RegisterUserCommand("carla", "Carla", "Password1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.AccountLimitReached", result.Error!.Code);
        Assert.Equal(2, await _db_context.UserAccounts.CountAsync());
    }

    [Fact]
    public async Task Register_WithoutHousehold_ReturnsNotFound()
    {
        var handler = new RegisterUserHandler(
            _db_context,
            new CurrentUser(_user_id, Guid.NewGuid()),
            _password_hasher,
            _clock);

        var result = await handler.HandleAsync(new RegisterUserCommand("ana", "Ana", "Password1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("Household.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task Login_WithCorrectPassword_UpdatesLastLogin()
    {
        var registered = await RegisterAsync();
        var handler = new LoginHandler(_db_context, _password_hasher, _clock);

        var result = await handler.HandleAsync(new LoginCommand("ANA", "Password1"));

        Assert.True(result.IsSuccess);
        Assert.Equal(registered.Id, result.Value!.Id);
        Assert.Equal(_clock.UtcNow, result.Value.LastLoginAtUtc);
        var stored = await _db_context.UserAccounts.SingleAsync();
        Assert.Equal(0, stored.FailedLoginAttempts);
        Assert.Null(stored.LockoutEndUtc);
    }

    [Fact]
    public async Task Login_WithWrongPassword_RegistersFailedAttempt()
    {
        await RegisterAsync();
        var handler = new LoginHandler(_db_context, _password_hasher, _clock);

        var result = await handler.HandleAsync(new LoginCommand("ana", "WrongPassword1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.InvalidCredentials", result.Error!.Code);
        var stored = await _db_context.UserAccounts.SingleAsync();
        Assert.Equal(1, stored.FailedLoginAttempts);
        Assert.Null(stored.LockoutEndUtc);
    }

    [Fact]
    public async Task Login_UnknownUser_ReturnsInvalidCredentials()
    {
        var handler = new LoginHandler(_db_context, _password_hasher, _clock);

        var result = await handler.HandleAsync(new LoginCommand("nadie", "Password1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.InvalidCredentials", result.Error!.Code);
    }

    [Fact]
    public async Task Login_WithEmptyUsername_ReturnsInvalidCredentials()
    {
        var handler = new LoginHandler(_db_context, _password_hasher, _clock);

        var result = await handler.HandleAsync(new LoginCommand("   ", "Password1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.InvalidCredentials", result.Error!.Code);
    }

    [Fact]
    public async Task Login_WhenHashNeedsRehash_UpdatesPasswordHash()
    {
        var hasher = new RehashingPasswordHasher();
        var register_handler = new RegisterUserHandler(_db_context, _current_user, hasher, _clock);
        var register_result = await register_handler.HandleAsync(new RegisterUserCommand("ana", "Ana", "Password1"));
        Assert.True(register_result.IsSuccess);

        var login_handler = new LoginHandler(_db_context, hasher, _clock);
        var login_result = await login_handler.HandleAsync(new LoginCommand("ana", "Password1"));

        Assert.True(login_result.IsSuccess);
        var stored = await _db_context.UserAccounts.SingleAsync();
        Assert.Equal("fake:Password1:2", stored.PasswordHash);
    }

    [Fact]
    public async Task Login_LocksAccountAfterMaxAttempts_AndAllowsAfterExpiry()
    {
        await RegisterAsync();
        var handler = new LoginHandler(_db_context, _password_hasher, _clock);

        Result<UserAccountDto>? last_result = null;
        for (var attempt = 0; attempt < IdentityPolicy.max_failed_attempts; attempt++)
        {
            last_result = await handler.HandleAsync(new LoginCommand("ana", "WrongPassword1"));
        }

        Assert.NotNull(last_result);
        Assert.Equal("User.LockedOut", last_result!.Error!.Code);
        var stored = await _db_context.UserAccounts.SingleAsync();
        Assert.Equal(IdentityPolicy.max_failed_attempts, stored.FailedLoginAttempts);
        Assert.Equal(_clock.UtcNow.Add(IdentityPolicy.lockout_duration), stored.LockoutEndUtc);

        var while_locked = await handler.HandleAsync(new LoginCommand("ana", "Password1"));
        Assert.False(while_locked.IsSuccess);
        Assert.Equal("User.LockedOut", while_locked.Error!.Code);

        _clock.UtcNow = _clock.UtcNow.Add(IdentityPolicy.lockout_duration).AddMinutes(1);
        var after_lockout = await handler.HandleAsync(new LoginCommand("ana", "Password1"));

        Assert.True(after_lockout.IsSuccess);
        stored = await _db_context.UserAccounts.SingleAsync();
        Assert.Equal(0, stored.FailedLoginAttempts);
        Assert.Null(stored.LockoutEndUtc);
    }

    [Fact]
    public async Task ChangePassword_UpdatesHashAndAllowsNewPassword()
    {
        var registered = await RegisterAsync();
        var change_handler = new ChangePasswordHandler(
            _db_context,
            new CurrentUser(registered.Id, _household_id),
            _password_hasher,
            _clock);

        var change_result = await change_handler.HandleAsync(new ChangePasswordCommand("Password1", "NewPassword2"));

        Assert.True(change_result.IsSuccess);
        var stored = await _db_context.UserAccounts.SingleAsync();
        Assert.Equal("fake:NewPassword2", stored.PasswordHash);

        var login_handler = new LoginHandler(_db_context, _password_hasher, _clock);
        var old_login = await login_handler.HandleAsync(new LoginCommand("ana", "Password1"));
        Assert.False(old_login.IsSuccess);
        var new_login = await login_handler.HandleAsync(new LoginCommand("ana", "NewPassword2"));
        Assert.True(new_login.IsSuccess);
    }

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_Fails()
    {
        var registered = await RegisterAsync();
        var handler = new ChangePasswordHandler(
            _db_context,
            new CurrentUser(registered.Id, _household_id),
            _password_hasher,
            _clock);

        var result = await handler.HandleAsync(new ChangePasswordCommand("WrongPassword1", "NewPassword2"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.CurrentPasswordInvalid", result.Error!.Code);
    }

    [Fact]
    public async Task ChangePassword_RejectsWeakNewPassword()
    {
        var registered = await RegisterAsync();
        var handler = new ChangePasswordHandler(
            _db_context,
            new CurrentUser(registered.Id, _household_id),
            _password_hasher,
            _clock);

        var result = await handler.HandleAsync(new ChangePasswordCommand("Password1", "short"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.PasswordTooShort", result.Error!.Code);
    }

    [Fact]
    public async Task ChangePassword_ForUnknownUser_ReturnsNotFound()
    {
        var handler = new ChangePasswordHandler(
            _db_context,
            new CurrentUser(Guid.NewGuid(), _household_id),
            _password_hasher,
            _clock);

        var result = await handler.HandleAsync(new ChangePasswordCommand("Password1", "NewPassword2"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task ChangePassword_WhenAccountIsLocked_ReturnsLockedOut()
    {
        var registered = await RegisterAsync();
        var login_handler = new LoginHandler(_db_context, _password_hasher, _clock);
        for (var attempt = 0; attempt < IdentityPolicy.max_failed_attempts; attempt++)
        {
            await login_handler.HandleAsync(new LoginCommand("ana", "WrongPassword1"));
        }

        var handler = new ChangePasswordHandler(
            _db_context,
            new CurrentUser(registered.Id, _household_id),
            _password_hasher,
            _clock);
        var result = await handler.HandleAsync(new ChangePasswordCommand("Password1", "NewPassword2"));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.LockedOut", result.Error!.Code);
    }

    private RegisterUserHandler CreateRegisterHandler() =>
        new(_db_context, _current_user, _password_hasher, _clock);

    private async Task<UserAccountDto> RegisterAsync(string username = "ana")
    {
        var handler = CreateRegisterHandler();
        var result = await handler.HandleAsync(new RegisterUserCommand(username, "Ana", "Password1"));
        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    private sealed class FakePasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"fake:{password}";

        public PasswordVerificationResult Verify(string password, string password_hash) =>
            password_hash == $"fake:{password}"
                ? PasswordVerificationResult.Success
                : PasswordVerificationResult.Failed;
    }

    private sealed class RehashingPasswordHasher : IPasswordHasher
    {
        private int _hash_calls;

        public string Hash(string password) => $"fake:{password}:{++_hash_calls}";

        public PasswordVerificationResult Verify(string password, string password_hash) =>
            password_hash.StartsWith($"fake:{password}:", StringComparison.Ordinal)
                ? PasswordVerificationResult.SuccessRehashNeeded
                : PasswordVerificationResult.Failed;
    }

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; set; }
    }
}
