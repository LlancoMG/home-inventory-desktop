using HomeInventory.Application.Audit;
using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Audit;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Users;

public sealed class UpdateUserProfileTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly ProfileTestClock _clock = new();

    public UpdateUserProfileTests()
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
    public void ChangeDisplayName_TrimsFallsBackToUsernameAndValidatesLength()
    {
        var user = UserAccount.Create(_household_id, "ana", "Ana", "hash", _clock.UtcNow).Value!;

        Assert.True(user.ChangeDisplayName("  Ana María  ", _clock.UtcNow).IsSuccess);
        Assert.Equal("Ana María", user.DisplayName);
        Assert.True(user.ChangeDisplayName(" ", _clock.UtcNow).IsSuccess);
        Assert.Equal("ana", user.DisplayName);

        var too_long = user.ChangeDisplayName(new string('x', 201), _clock.UtcNow);
        Assert.False(too_long.IsSuccess);
        Assert.Equal("User.DisplayNameTooLong", too_long.Error!.Code);
        Assert.Equal("ana", user.DisplayName);
    }

    [Fact]
    public async Task UpdateUserProfile_AdministratorResetsPasswordAndNameOfAnotherAccount()
    {
        var admin = await AddUserAsync("ana", UserRole.Administrator);
        var editor = await AddUserAsync("beto", UserRole.Editor, locked_out: true);
        await using (var db_context = CreateContext(admin))
        {
            var result = await CreateHandler(db_context, admin, UserRole.Administrator)
                .HandleAsync(new UpdateUserProfileCommand(editor, "Beto Gómez", "nueva1234"));

            Assert.True(result.IsSuccess);
            Assert.Equal("Beto Gómez", result.Value!.DisplayName);
            Assert.Null(result.Value.LockoutEndUtc);
        }

        await using var check_context = CreateContext();
        var stored = await check_context.UserAccounts.SingleAsync(user => user.Id == editor);
        Assert.Equal("hash:nueva1234", stored.PasswordHash);
        Assert.Equal(UserRole.Editor, stored.Role);
        Assert.Equal(0, stored.FailedLoginAttempts);
    }

    [Fact]
    public async Task UpdateUserProfile_RecordsAuditWithoutThePassword()
    {
        var admin = await AddUserAsync("ana", UserRole.Administrator);
        var editor = await AddUserAsync("beto", UserRole.Editor);
        await using (var db_context = CreateContext(admin))
        {
            await CreateHandler(db_context, admin, UserRole.Administrator)
                .HandleAsync(new UpdateUserProfileCommand(editor, "Beto", "secreta1234"));
        }

        await using var check_context = CreateContext();
        var entry = await check_context.AuditEntries
            .SingleAsync(audit => audit.EntityId == editor && audit.Action == AuditAction.Updated);
        var changes = AuditChanges.Deserialize(entry.Changes);
        Assert.Equal(admin, entry.UserId);
        Assert.Contains(changes, change => change.Field == nameof(UserAccount.DisplayName) && change.NewValue == "Beto");
        var password_change = Assert.Single(changes, change => change.Field == nameof(UserAccount.PasswordHash));
        Assert.Null(password_change.OldValue);
        Assert.Equal("(cambiada)", password_change.NewValue);
        Assert.DoesNotContain("secreta1234", entry.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("hash:", entry.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateUserProfile_WithoutPassword_KeepsThePasswordAndOnlyRenames()
    {
        var admin = await AddUserAsync("ana", UserRole.Administrator);
        await using var db_context = CreateContext(admin);

        var result = await CreateHandler(db_context, admin, UserRole.Administrator)
            .HandleAsync(new UpdateUserProfileCommand(admin, "Ana Admin", null));
        var unchanged = await CreateHandler(db_context, admin, UserRole.Administrator)
            .HandleAsync(new UpdateUserProfileCommand(admin, null, string.Empty));

        Assert.Equal("Ana Admin", result.Value!.DisplayName);
        Assert.Equal("Ana Admin", unchanged.Value!.DisplayName);
        Assert.Equal("hash", (await db_context.UserAccounts.SingleAsync(user => user.Id == admin)).PasswordHash);
    }

    [Fact]
    public async Task UpdateUserProfile_OwnPassword_IsRejected()
    {
        var admin = await AddUserAsync("ana", UserRole.Administrator);
        await using var db_context = CreateContext(admin);

        var result = await CreateHandler(db_context, admin, UserRole.Administrator)
            .HandleAsync(new UpdateUserProfileCommand(admin, "Otra", "nueva1234"));

        Assert.Equal(UpdateUserProfileHandler.OwnPasswordReset, result.Error);
        await using var check_context = CreateContext();
        var stored = await check_context.UserAccounts.SingleAsync(user => user.Id == admin);
        Assert.Equal("hash", stored.PasswordHash);
        Assert.Equal("ana", stored.DisplayName);
    }

    [Theory]
    [InlineData("corta1", "User.PasswordTooShort")]
    [InlineData("sololetras", "User.PasswordTooWeak")]
    public async Task UpdateUserProfile_WeakPassword_UsesTheSamePolicyAsNewAccounts(string password, string expected_code)
    {
        var admin = await AddUserAsync("ana", UserRole.Administrator);
        var editor = await AddUserAsync("beto", UserRole.Editor);
        await using var db_context = CreateContext(admin);

        var result = await CreateHandler(db_context, admin, UserRole.Administrator)
            .HandleAsync(new UpdateUserProfileCommand(editor, null, password));

        Assert.Equal(expected_code, result.Error!.Code);
    }

    [Fact]
    public async Task UpdateUserProfile_InvalidNameOrMissingAccount_Fails()
    {
        var admin = await AddUserAsync("ana", UserRole.Administrator);
        await using var db_context = CreateContext(admin);
        var handler = CreateHandler(db_context, admin, UserRole.Administrator);

        var too_long = await handler.HandleAsync(new UpdateUserProfileCommand(admin, new string('x', 201), null));
        var missing = await handler.HandleAsync(new UpdateUserProfileCommand(Guid.NewGuid(), "Nadie", null));

        Assert.Equal("User.DisplayNameTooLong", too_long.Error!.Code);
        Assert.Equal(ErrorType.Validation, too_long.Error.Type);
        Assert.Equal(UserErrors.NotFound, missing.Error);
    }

    [Theory]
    [InlineData(UserRole.Editor)]
    [InlineData(UserRole.ReadOnly)]
    public async Task UpdateUserProfile_RequiresAdministrator(UserRole role)
    {
        var admin = await AddUserAsync("ana", UserRole.Administrator);
        var user = await AddUserAsync("carla", role);
        await using var db_context = CreateContext(user);

        var result = await CreateHandler(db_context, user, role)
            .HandleAsync(new UpdateUserProfileCommand(admin, "Tomada", "nueva1234"));

        Assert.Equal(RolePolicy.AdministratorRequired, result.Error);
        await using var check_context = CreateContext();
        Assert.Equal("hash", (await check_context.UserAccounts.SingleAsync(account => account.Id == admin)).PasswordHash);
    }

    private UpdateUserProfileHandler CreateHandler(AppDbContext db_context, Guid user_id, UserRole role) =>
        new(db_context, new CurrentUser(user_id, _household_id, role), new PlainPasswordHasher(), _clock);

    private AppDbContext CreateContext(Guid? user_id = null) => new(_options, _household_id, user_id);

    private async Task<Guid> AddUserAsync(string username, UserRole role, bool locked_out = false)
    {
        await using var db_context = CreateContext();
        var user = UserAccount.Create(_household_id, username, null, "hash", _clock.UtcNow, role).Value!;
        if (locked_out)
        {
            for (var attempt = 0; attempt < IdentityPolicy.max_failed_attempts; attempt++)
            {
                user.RecordFailedLogin(_clock.UtcNow, IdentityPolicy.max_failed_attempts, IdentityPolicy.lockout_duration);
            }
        }

        db_context.UserAccounts.Add(user);
        await db_context.SaveChangesAsync();
        return user.Id;
    }

    private sealed class ProfileTestClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class PlainPasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => "hash:" + password;

        public PasswordVerificationResult Verify(string password, string password_hash) =>
            password_hash == "hash:" + password ? PasswordVerificationResult.Success : PasswordVerificationResult.Failed;
    }
}
