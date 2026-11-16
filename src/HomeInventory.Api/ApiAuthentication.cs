using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Threading.RateLimiting;
using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace HomeInventory.Api;

/// <summary>
/// Registra autenticación JWT, el servicio de sesiones y el limitador de tasa
/// de los endpoints de autenticación.
/// </summary>
public static class ApiAuthentication
{
    public const int auth_permit_limit = 10;

    public static IServiceCollection AddHomeInventoryAuthentication(
        this IServiceCollection services,
        JwtOptions jwt_options)
    {
        ArgumentNullException.ThrowIfNull(jwt_options);
        jwt_options.Validate();

        services.AddSingleton(jwt_options);
        services.AddSingleton(jwt_options.TokenSettings);
        services.AddHttpContextAccessor();
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddScoped<AuthSessionService>();
        services.AddScoped<LoginHandler>();
        services.AddSingleton<ApiAuthenticationRegistration>();

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt_options.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt_options.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwt_options.SigningKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = JwtRegisteredClaimNames.UniqueName
                };
            });

        services.AddAuthorization();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(
                ApiEndpoints.auth_rate_limit_policy,
                http_context => RateLimitPartition.GetFixedWindowLimiter(
                    http_context.Connection.RemoteIpAddress?.ToString() ?? "local",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = auth_permit_limit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        });

        return services;
    }
}

internal sealed class ApiAuthenticationRegistration
{
}
