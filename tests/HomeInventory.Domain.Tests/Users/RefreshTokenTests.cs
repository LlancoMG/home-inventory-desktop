using HomeInventory.Domain.Users;

namespace HomeInventory.Domain.Tests.Users;

public sealed class RefreshTokenTests
{
    private static readonly DateTimeOffset now = new(2026, 10, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithValidData_IsActiveUntilExpiration()
    {
        var result = RefreshToken.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "hash",
            now.AddDays(30),
            now);

        Assert.True(result.IsSuccess);
        var token = result.Value!;
        Assert.Equal("hash", token.TokenHash);
        Assert.True(token.IsActive(now));
        Assert.True(token.IsActive(now.AddDays(29)));
        Assert.False(token.IsActive(now.AddDays(30)));
    }

    [Theory]
    [InlineData("RefreshToken.HouseholdRequired")]
    [InlineData("RefreshToken.UserRequired")]
    [InlineData("RefreshToken.HashRequired")]
    public void Create_WithInvalidData_Fails(string expected_code)
    {
        var household_id = expected_code == "RefreshToken.HouseholdRequired"
            ? Guid.Empty
            : Guid.NewGuid();
        var user_id = expected_code == "RefreshToken.UserRequired"
            ? Guid.Empty
            : Guid.NewGuid();
        var token_hash = expected_code == "RefreshToken.HashRequired"
            ? " "
            : "hash";

        var result = RefreshToken.Create(
            household_id,
            user_id,
            token_hash,
            now.AddDays(30),
            now);

        Assert.False(result.IsSuccess);
        Assert.Equal(expected_code, result.Error!.Code);
    }

    [Fact]
    public void Create_WithTooLongHash_Fails()
    {
        var result = RefreshToken.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new string('a', 129),
            now.AddDays(30),
            now);

        Assert.False(result.IsSuccess);
        Assert.Equal("RefreshToken.HashTooLong", result.Error!.Code);
    }

    [Fact]
    public void Create_WithExpirationBeforeIssue_Fails()
    {
        var result = RefreshToken.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "hash",
            now,
            now);

        Assert.False(result.IsSuccess);
        Assert.Equal("RefreshToken.ExpirationInvalid", result.Error!.Code);
    }

    [Fact]
    public void Revoke_DeactivatesAndStoresReplacement()
    {
        var token = CreateToken();

        var result = token.Revoke(now.AddMinutes(1), "replacement");

        Assert.True(result.IsSuccess);
        Assert.False(token.IsActive(now.AddMinutes(1)));
        Assert.Equal(now.AddMinutes(1), token.RevokedAtUtc);
        Assert.Equal("replacement", token.ReplacedByTokenHash);
        Assert.Equal(2, token.Version);
    }

    [Fact]
    public void Revoke_WhenAlreadyRevoked_IsIdempotent()
    {
        var token = CreateToken();
        token.Revoke(now.AddMinutes(1), "first");

        var result = token.Revoke(now.AddMinutes(2), "second");

        Assert.True(result.IsSuccess);
        Assert.Equal(now.AddMinutes(1), token.RevokedAtUtc);
        Assert.Equal("first", token.ReplacedByTokenHash);
    }

    [Fact]
    public void Revoke_WithTooLongReplacement_Fails()
    {
        var token = CreateToken();

        var result = token.Revoke(now.AddMinutes(1), new string('a', 129));

        Assert.False(result.IsSuccess);
        Assert.Equal("RefreshToken.ReplacementHashTooLong", result.Error!.Code);
        Assert.True(token.IsActive(now));
    }

    private static RefreshToken CreateToken() =>
        RefreshToken.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "hash",
            now.AddDays(30),
            now).Value!;
}
