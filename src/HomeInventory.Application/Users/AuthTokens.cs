using System.Security.Cryptography;
using System.Text;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Users;

/// <summary>
/// Tiempos de vida de la sesiÃ³n. El token de acceso es corto; el de refresco
/// se rota en cada uso y se guarda hasheado en la base.
/// </summary>
public sealed record AuthTokenSettings
{
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);

    public TimeSpan RefreshTokenLifetime { get; init; } = TimeSpan.FromDays(30);
}

public sealed record AccessTokenResult(string Token, DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Puerto de Application para emitir el token de acceso. La implementaciÃ³n
/// concreta (JWT) vive en la capa Api.
/// </summary>
public interface IAccessTokenIssuer
{
    AccessTokenResult Issue(UserAccountDto user, DateTimeOffset issued_at_utc);
}

public sealed record AuthSessionDto(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAtUtc,
    UserAccountDto User);

public static class AuthErrors
{
    public static readonly Error RefreshTokenRequired = new(
        "Auth.RefreshTokenRequired",
        "El token de refresco es obligatorio.",
        ErrorType.Validation);

    public static readonly Error InvalidRefreshToken = new(
        "Auth.InvalidRefreshToken",
        "El token de refresco no es vÃ¡lido o expirÃ³.",
        ErrorType.Unauthorized);
}

/// <summary>
/// Crea, rota y revoca sesiones. La rotaciÃ³n invalida el token anterior antes
/// de entregar el siguiente; una reutilizaciÃ³n posterior se rechaza.
/// </summary>
public sealed class AuthSessionService
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;
    private readonly IAccessTokenIssuer _access_token_issuer;
    private readonly AuthTokenSettings _settings;

    public AuthSessionService(
        IAppDbContext db_context,
        IClock clock,
        IAccessTokenIssuer access_token_issuer,
        AuthTokenSettings settings)
    {
        _db_context = db_context;
        _clock = clock;
        _access_token_issuer = access_token_issuer;
        _settings = settings;
    }

    public async Task<Result<AuthSessionDto>> CreateSessionAsync(
        UserAccountDto user,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var occurred_at_utc = _clock.UtcNow;
        var refresh_token = CreateRefreshToken();
        var refresh_result = RefreshToken.Create(
            user.HouseholdId,
            user.Id,
            HashRefreshToken(refresh_token),
            occurred_at_utc.Add(_settings.RefreshTokenLifetime),
            occurred_at_utc);

        if (!refresh_result.IsSuccess)
        {
            return Result<AuthSessionDto>.Failure(new Error(
                refresh_result.Error!.Code,
                refresh_result.Error.Message,
                ErrorType.Validation));
        }

        var stored_token = refresh_result.Value!;
        _db_context.RefreshTokens.Add(stored_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result<AuthSessionDto>.Success(CreateDto(
            user,
            refresh_token,
            stored_token,
            occurred_at_utc));
    }

    public async Task<Result<AuthSessionDto>> RefreshAsync(
        string? refresh_token,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(refresh_token))
        {
            return Result<AuthSessionDto>.Failure(AuthErrors.RefreshTokenRequired);
        }

        var occurred_at_utc = _clock.UtcNow;
        var token_hash = HashRefreshToken(refresh_token);
        var stored_token = await _db_context.RefreshTokens
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                token => token.TokenHash == token_hash && token.DeletedAtUtc == null,
                cancellation_token);

        if (stored_token is null || !stored_token.IsActive(occurred_at_utc))
        {
            return Result<AuthSessionDto>.Failure(AuthErrors.InvalidRefreshToken);
        }

        var user = await _db_context.UserAccounts
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                account => account.Id == stored_token.UserId && account.DeletedAtUtc == null,
                cancellation_token);

        if (user is null)
        {
            return Result<AuthSessionDto>.Failure(AuthErrors.InvalidRefreshToken);
        }

        var new_refresh_token = CreateRefreshToken();
        var new_token_result = RefreshToken.Create(
            user.HouseholdId,
            user.Id,
            HashRefreshToken(new_refresh_token),
            occurred_at_utc.Add(_settings.RefreshTokenLifetime),
            occurred_at_utc);

        if (!new_token_result.IsSuccess)
        {
            return Result<AuthSessionDto>.Failure(new Error(
                new_token_result.Error!.Code,
                new_token_result.Error.Message,
                ErrorType.Validation));
        }

        var new_stored_token = new_token_result.Value!;
        var revoke_result = stored_token.Revoke(occurred_at_utc, new_stored_token.TokenHash);
        if (!revoke_result.IsSuccess)
        {
            return Result<AuthSessionDto>.Failure(new Error(
                revoke_result.Error!.Code,
                revoke_result.Error.Message,
                ErrorType.Validation));
        }

        _db_context.RefreshTokens.Add(new_stored_token);

        try
        {
            await _db_context.SaveChangesAsync(cancellation_token);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<AuthSessionDto>.Failure(AuthErrors.InvalidRefreshToken);
        }

        return Result<AuthSessionDto>.Success(CreateDto(
            UserAccountDto.From(user),
            new_refresh_token,
            new_stored_token,
            occurred_at_utc));
    }

    public async Task<Result> RevokeAsync(
        string? refresh_token,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(refresh_token))
        {
            return Result.Success();
        }

        var occurred_at_utc = _clock.UtcNow;
        var token_hash = HashRefreshToken(refresh_token);
        var stored_token = await _db_context.RefreshTokens
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                token => token.TokenHash == token_hash && token.DeletedAtUtc == null,
                cancellation_token);

        if (stored_token is null || !stored_token.IsActive(occurred_at_utc))
        {
            return Result.Success();
        }

        stored_token.Revoke(occurred_at_utc);

        try
        {
            await _db_context.SaveChangesAsync(cancellation_token);
        }
        catch (DbUpdateConcurrencyException)
        {
            // El cierre de sesiÃ³n es idempotente aunque otra peticiÃ³n lo ganara.
        }

        return Result.Success();
    }

    private AuthSessionDto CreateDto(
        UserAccountDto user,
        string refresh_token,
        RefreshToken stored_token,
        DateTimeOffset occurred_at_utc)
    {
        var access_token = _access_token_issuer.Issue(user, occurred_at_utc);
        return new AuthSessionDto(
            access_token.Token,
            access_token.ExpiresAtUtc,
            refresh_token,
            stored_token.ExpiresAtUtc,
            user);
    }

    private static string CreateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string HashRefreshToken(string refresh_token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refresh_token)));
}

