using System.Security.Cryptography;
using System.Text;
using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Users;

public sealed class AuthSessionServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly UserAccount _user;
    private readonly AuthSessionService _service;

    public AuthSessionServiceTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _clock = new TestClock(new DateTimeOffset(2026, 10, 28, 12, 0, 0, TimeSpan.Zero));
        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();
        _db_context.Households.Add(Household.Create(_household_id, "Mi hogar").Value!);
        _user = UserAccount.Create(_household_id, "ana", "Ana", "hash", _clock.UtcNow).Value!;
        _db_context.UserAccounts.Add(_user);
        _db_context.SaveChanges();

        _service = new AuthSessionService(
            _db_context,
            _clock,
            new FakeAccessTokenIssuer(),
            new AuthTokenSettings());
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task CreateSession_PersistsOnlyTheRefreshTokenHash()
    {
        var result = await _service.CreateSessionAsync(UserAccountDto.From(_user));

        Assert.True(result.IsSuccess);
        var session = result.Value!;
        Assert.StartsWith("access-", session.AccessToken);
        Assert.False(string.IsNullOrWhiteSpace(session.RefreshToken));
        Assert.Equal(_user.Id, session.User.Id);
        Assert.Equal(_clock.UtcNow.AddDays(30), session.RefreshTokenExpiresAtUtc);

        var stored = await _db_context.RefreshTokens.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(Hash(session.RefreshToken), stored.TokenHash);
        Assert.NotEqual(session.RefreshToken, stored.TokenHash);
        Assert.True(stored.IsActive(_clock.UtcNow));
    }

    [Fact]
    public async Task Refresh_RotatesAndRejectsTheOldToken()
    {
        var created = (await _service.CreateSessionAsync(UserAccountDto.From(_user))).Value!;

        var refreshed = await _service.RefreshAsync(created.RefreshToken);

        Assert.True(refreshed.IsSuccess);
        Assert.NotEqual(created.RefreshToken, refreshed.Value!.RefreshToken);
        var old_token = await _db_context.RefreshTokens
            .IgnoreQueryFilters()
            .SingleAsync(token => token.TokenHash == Hash(created.RefreshToken));
        Assert.False(old_token.IsActive(_clock.UtcNow));
        Assert.Equal(Hash(refreshed.Value.RefreshToken), old_token.ReplacedByTokenHash);

        var reuse = await _service.RefreshAsync(created.RefreshToken);

        Assert.False(reuse.IsSuccess);
        Assert.Equal("Auth.InvalidRefreshToken", reuse.Error!.Code);
    }

    [Fact]
    public async Task CreateSession_WithInvalidRefreshLifetime_ReturnsValidationError()
    {
        var service = new AuthSessionService(
            _db_context,
            _clock,
            new FakeAccessTokenIssuer(),
            new AuthTokenSettings { RefreshTokenLifetime = TimeSpan.FromMinutes(-1) });

        var result = await service.CreateSessionAsync(UserAccountDto.From(_user));

        Assert.False(result.IsSuccess);
        Assert.Equal("RefreshToken.ExpirationInvalid", result.Error!.Code);
        Assert.Empty(await _db_context.RefreshTokens.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Refresh_WithInvalidRefreshLifetime_ReturnsValidationError()
    {
        var created = (await _service.CreateSessionAsync(UserAccountDto.From(_user))).Value!;
        var service = new AuthSessionService(
            _db_context,
            _clock,
            new FakeAccessTokenIssuer(),
            new AuthTokenSettings { RefreshTokenLifetime = TimeSpan.FromMinutes(-1) });

        var result = await service.RefreshAsync(created.RefreshToken);

        Assert.False(result.IsSuccess);
        Assert.Equal("RefreshToken.ExpirationInvalid", result.Error!.Code);
    }

    [Fact]
    public async Task Refresh_WithUnknownToken_Fails()
    {
        var result = await _service.RefreshAsync("no-existe");

        Assert.False(result.IsSuccess);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error!.Code);
    }

    [Fact]
    public async Task Refresh_WithEmptyToken_ReturnsValidationError()
    {
        var result = await _service.RefreshAsync(" ");

        Assert.False(result.IsSuccess);
        Assert.Equal("Auth.RefreshTokenRequired", result.Error!.Code);
    }

    [Fact]
    public async Task Refresh_WithExpiredToken_Fails()
    {
        var created = (await _service.CreateSessionAsync(UserAccountDto.From(_user))).Value!;
        _clock.UtcNow = _clock.UtcNow.AddDays(31);

        var result = await _service.RefreshAsync(created.RefreshToken);

        Assert.False(result.IsSuccess);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error!.Code);
    }

    [Fact]
    public async Task Refresh_WhenUserWasDeleted_Fails()
    {
        var created = (await _service.CreateSessionAsync(UserAccountDto.From(_user))).Value!;
        _user.Delete(_clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var result = await _service.RefreshAsync(created.RefreshToken);

        Assert.False(result.IsSuccess);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error!.Code);
    }

    [Fact]
    public async Task Revoke_RevokesTheTokenAndIsIdempotent()
    {
        var created = (await _service.CreateSessionAsync(UserAccountDto.From(_user))).Value!;

        var first = await _service.RevokeAsync(created.RefreshToken);
        var second = await _service.RevokeAsync(created.RefreshToken);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        var stored = await _db_context.RefreshTokens.IgnoreQueryFilters().SingleAsync();
        Assert.False(stored.IsActive(_clock.UtcNow));
        Assert.NotNull(stored.RevokedAtUtc);

        var refresh_after_logout = await _service.RefreshAsync(created.RefreshToken);
        Assert.False(refresh_after_logout.IsSuccess);
    }

    [Fact]
    public async Task Revoke_WithEmptyToken_IsIdempotent()
    {
        var result = await _service.RevokeAsync(" ");

        Assert.True(result.IsSuccess);
        Assert.Empty(await _db_context.RefreshTokens.IgnoreQueryFilters().ToListAsync());
    }

    private static string Hash(string refresh_token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refresh_token)));

    private sealed class FakeAccessTokenIssuer : IAccessTokenIssuer
    {
        public AccessTokenResult Issue(UserAccountDto user, DateTimeOffset issued_at_utc) =>
            new($"access-{user.Id:D}", issued_at_utc.AddMinutes(15));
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
