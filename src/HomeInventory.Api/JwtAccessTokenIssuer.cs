using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using HomeInventory.Application.Users;
using Microsoft.IdentityModel.Tokens;

namespace HomeInventory.Api;

public sealed class JwtAccessTokenIssuer : IAccessTokenIssuer
{
    private readonly JwtOptions _options;
    private readonly AuthTokenSettings _token_settings;

    public JwtAccessTokenIssuer(JwtOptions options, AuthTokenSettings token_settings)
    {
        _options = options;
        _token_settings = token_settings;
    }

    public AccessTokenResult Issue(UserAccountDto user, DateTimeOffset issued_at_utc)
    {
        var expires_at_utc = issued_at_utc.Add(_token_settings.AccessTokenLifetime);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString("D")),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.Username),
            new Claim("household_id", user.HouseholdId.ToString("D")),
            new Claim("display_name", user.DisplayName)
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: issued_at_utc.UtcDateTime,
            expires: expires_at_utc.UtcDateTime,
            signingCredentials: credentials);

        return new AccessTokenResult(
            new JwtSecurityTokenHandler().WriteToken(token),
            expires_at_utc);
    }
}
