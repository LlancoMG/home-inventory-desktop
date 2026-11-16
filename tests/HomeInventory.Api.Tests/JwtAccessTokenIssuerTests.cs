using System.IdentityModel.Tokens.Jwt;
using System.Text;
using HomeInventory.Application.Users;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace HomeInventory.Api.Tests;

public sealed class JwtAccessTokenIssuerTests
{
    [Fact]
    public void Issue_CreatesValidJwtWithUserClaims()
    {
        var options = CreateOptions();
        var issuer = new JwtAccessTokenIssuer(options, options.TokenSettings);
        var user = new UserAccountDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ana",
            "Ana",
            null,
            null);
        var issued_at = DateTimeOffset.UtcNow;

        var result = issuer.Issue(user, issued_at);

        Assert.Equal(issued_at.AddMinutes(15), result.ExpiresAtUtc);
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = handler.ValidateToken(
            result.Token,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = options.Issuer,
                ValidateAudience = true,
                ValidAudience = options.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(options.SigningKey)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30)
            },
            out var validated_token);

        Assert.Equal(user.Id.ToString("D"), principal.FindFirst("sub")?.Value);
        Assert.Equal(user.HouseholdId.ToString("D"), principal.FindFirst("household_id")?.Value);
        Assert.Equal("ana", principal.FindFirst("unique_name")?.Value);
        Assert.Equal("Ana", principal.FindFirst("display_name")?.Value);
        Assert.Equal(options.Issuer, validated_token.Issuer);
    }

    [Fact]
    public void Validate_WithShortSigningKey_Throws()
    {
        var options = new JwtOptions
        {
            SigningKey = "short"
        };

        var exception = Assert.Throws<InvalidOperationException>(() => options.Validate());

        Assert.Contains("32 bytes", exception.Message);
    }

    [Fact]
    public void Validate_WithInvalidLifetimes_Throws()
    {
        var access_options = CreateOptions();
        access_options = new JwtOptions
        {
            Issuer = access_options.Issuer,
            Audience = access_options.Audience,
            SigningKey = access_options.SigningKey,
            TokenSettings = new AuthTokenSettings
            {
                AccessTokenLifetime = TimeSpan.Zero
            }
        };
        var refresh_options = new JwtOptions
        {
            Issuer = access_options.Issuer,
            Audience = access_options.Audience,
            SigningKey = access_options.SigningKey,
            TokenSettings = new AuthTokenSettings
            {
                RefreshTokenLifetime = TimeSpan.Zero
            }
        };

        Assert.Throws<InvalidOperationException>(() => access_options.Validate());
        Assert.Throws<InvalidOperationException>(() => refresh_options.Validate());
    }

    [Fact]
    public void Validate_WithoutIssuerOrAudience_Throws()
    {
        var without_issuer = new JwtOptions
        {
            Issuer = " ",
            Audience = "HomeInventory.Tests",
            SigningKey = "test-signing-key-with-at-least-32-bytes"
        };
        var without_audience = new JwtOptions
        {
            Issuer = "HomeInventory.Tests",
            Audience = " ",
            SigningKey = "test-signing-key-with-at-least-32-bytes"
        };

        Assert.Throws<InvalidOperationException>(() => without_issuer.Validate());
        Assert.Throws<InvalidOperationException>(() => without_audience.Validate());
    }

    [Fact]
    public void Validate_WithValidOptions_DoesNotThrow()
    {
        var options = CreateOptions();

        options.Validate();
    }

    private static JwtOptions CreateOptions() => new()
    {
        Issuer = "HomeInventory.Tests",
        Audience = "HomeInventory.Tests",
        SigningKey = "test-signing-key-with-at-least-32-bytes"
    };
}
