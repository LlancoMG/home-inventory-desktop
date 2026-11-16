using HomeInventory.Domain.Users;

namespace HomeInventory.Domain.Tests.Users;

public sealed class UserAccountTests
{
    private static readonly DateTimeOffset now = new(2026, 10, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_NormalizesUsernameAndSetsPasswordMetadata()
    {
        var result = UserAccount.Create(Guid.NewGuid(), "  Ana  ", null, "hash", now);

        Assert.True(result.IsSuccess);
        var user = result.Value!;
        Assert.Equal("Ana", user.Username);
        Assert.Equal("ANA", user.NormalizedUsername);
        Assert.Equal("Ana", user.DisplayName);
        Assert.Equal("hash", user.PasswordHash);
        Assert.Equal(now, user.PasswordChangedAtUtc);
        Assert.False(user.IsLockedOut(now));
        Assert.Equal(0, user.FailedLoginAttempts);
    }

    [Theory]
    [InlineData("", "User.UsernameRequired")]
    [InlineData("  ", "User.UsernameRequired")]
    [InlineData("ab", "User.UsernameTooShort")]
    public void Create_RejectsInvalidUsername(string username, string expected_code)
    {
        var result = UserAccount.Create(Guid.NewGuid(), username, "Ana", "hash", now);

        Assert.False(result.IsSuccess);
        Assert.Equal(expected_code, result.Error!.Code);
    }

    [Fact]
    public void Create_RejectsTooLongUsername()
    {
        var result = UserAccount.Create(Guid.NewGuid(), new string('a', 101), "Ana", "hash", now);

        Assert.False(result.IsSuccess);
        Assert.Equal("User.UsernameTooLong", result.Error!.Code);
    }

    [Fact]
    public void Create_RejectsTooLongDisplayName()
    {
        var result = UserAccount.Create(Guid.NewGuid(), "ana", new string('a', 201), "hash", now);

        Assert.False(result.IsSuccess);
        Assert.Equal("User.DisplayNameTooLong", result.Error!.Code);
    }

    [Fact]
    public void Create_RejectsEmptyHousehold()
    {
        var result = UserAccount.Create(Guid.Empty, "ana", "Ana", "hash", now);

        Assert.False(result.IsSuccess);
        Assert.Equal("User.HouseholdRequired", result.Error!.Code);
    }

    [Fact]
    public void Create_RejectsEmptyPasswordHash()
    {
        var result = UserAccount.Create(Guid.NewGuid(), "ana", "Ana", " ", now);

        Assert.False(result.IsSuccess);
        Assert.Equal("User.PasswordHashRequired", result.Error!.Code);
    }

    [Fact]
    public void RecordFailedLogin_LocksAfterMaxAttempts()
    {
        var user = CreateUser();

        for (var attempt = 1; attempt < IdentityTestPolicy.max_failed_attempts; attempt++)
        {
            user.RecordFailedLogin(now, IdentityTestPolicy.max_failed_attempts, IdentityTestPolicy.lockout_duration);
            Assert.False(user.IsLockedOut(now));
            Assert.Equal(attempt, user.FailedLoginAttempts);
        }

        user.RecordFailedLogin(now, IdentityTestPolicy.max_failed_attempts, IdentityTestPolicy.lockout_duration);

        Assert.True(user.IsLockedOut(now));
        Assert.Equal(IdentityTestPolicy.max_failed_attempts, user.FailedLoginAttempts);
        Assert.Equal(now.Add(IdentityTestPolicy.lockout_duration), user.LockoutEndUtc);
    }

    [Fact]
    public void RecordFailedLogin_WhileLocked_DoesNotExtendLockout()
    {
        var user = CreateUser();
        for (var attempt = 0; attempt < IdentityTestPolicy.max_failed_attempts; attempt++)
        {
            user.RecordFailedLogin(now, IdentityTestPolicy.max_failed_attempts, IdentityTestPolicy.lockout_duration);
        }

        var lockout_end = user.LockoutEndUtc;
        user.RecordFailedLogin(now.AddMinutes(1), IdentityTestPolicy.max_failed_attempts, IdentityTestPolicy.lockout_duration);

        Assert.Equal(lockout_end, user.LockoutEndUtc);
        Assert.Equal(IdentityTestPolicy.max_failed_attempts, user.FailedLoginAttempts);
    }

    [Fact]
    public void RecordFailedLogin_AfterLockoutExpires_ResetsCounter()
    {
        var user = CreateUser();
        for (var attempt = 0; attempt < IdentityTestPolicy.max_failed_attempts; attempt++)
        {
            user.RecordFailedLogin(now, IdentityTestPolicy.max_failed_attempts, IdentityTestPolicy.lockout_duration);
        }

        var after_lockout = now.Add(IdentityTestPolicy.lockout_duration).AddMinutes(1);
        user.RecordFailedLogin(after_lockout, IdentityTestPolicy.max_failed_attempts, IdentityTestPolicy.lockout_duration);

        Assert.False(user.IsLockedOut(after_lockout));
        Assert.Equal(1, user.FailedLoginAttempts);
        Assert.Null(user.LockoutEndUtc);
    }

    [Fact]
    public void RecordSuccessfulLogin_ResetsLockout()
    {
        var user = CreateUser();
        for (var attempt = 0; attempt < IdentityTestPolicy.max_failed_attempts; attempt++)
        {
            user.RecordFailedLogin(now, IdentityTestPolicy.max_failed_attempts, IdentityTestPolicy.lockout_duration);
        }

        var login_at = now.Add(IdentityTestPolicy.lockout_duration).AddMinutes(1);
        user.RecordSuccessfulLogin(login_at);

        Assert.False(user.IsLockedOut(login_at));
        Assert.Equal(0, user.FailedLoginAttempts);
        Assert.Null(user.LockoutEndUtc);
        Assert.Equal(login_at, user.LastLoginAtUtc);
    }

    [Fact]
    public void ChangePassword_UpdatesHashAndResetsLockout()
    {
        var user = CreateUser();
        for (var attempt = 0; attempt < IdentityTestPolicy.max_failed_attempts; attempt++)
        {
            user.RecordFailedLogin(now, IdentityTestPolicy.max_failed_attempts, IdentityTestPolicy.lockout_duration);
        }

        var result = user.ChangePassword("new-hash", now.AddMinutes(20));

        Assert.True(result.IsSuccess);
        Assert.Equal("new-hash", user.PasswordHash);
        Assert.Equal(now.AddMinutes(20), user.PasswordChangedAtUtc);
        Assert.Equal(0, user.FailedLoginAttempts);
        Assert.Null(user.LockoutEndUtc);
    }

    [Fact]
    public void ChangePassword_RejectsEmptyHash()
    {
        var user = CreateUser();

        var result = user.ChangePassword(" ", now);

        Assert.False(result.IsSuccess);
        Assert.Equal("User.PasswordHashRequired", result.Error!.Code);
    }

    private static UserAccount CreateUser() =>
        UserAccount.Create(Guid.NewGuid(), "ana", "Ana", "hash", now).Value!;

    private static class IdentityTestPolicy
    {
        public const int max_failed_attempts = 5;
        public static readonly TimeSpan lockout_duration = TimeSpan.FromMinutes(15);
    }
}
