using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Users;

/// <summary>
/// Token de refresco persistido. Solo se guarda su hash; el valor original
/// viaja una única vez al cliente y nunca se almacena en la base.
/// </summary>
public sealed class RefreshToken : Entity
{
    private RefreshToken() : base()
    {
        TokenHash = string.Empty;
    }

    private RefreshToken(
        Guid household_id,
        Guid user_id,
        string token_hash,
        DateTimeOffset expires_at_utc) : base(household_id)
    {
        UserId = user_id;
        TokenHash = token_hash;
        ExpiresAtUtc = expires_at_utc;
    }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public string? ReplacedByTokenHash { get; private set; }

    public bool IsActive(DateTimeOffset occurred_at_utc) =>
        RevokedAtUtc is null && ExpiresAtUtc > occurred_at_utc;

    public static DomainResult<RefreshToken> Create(
        Guid household_id,
        Guid user_id,
        string token_hash,
        DateTimeOffset expires_at_utc,
        DateTimeOffset occurred_at_utc)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<RefreshToken>.Failure(
                "RefreshToken.HouseholdRequired",
                "El hogar del token es obligatorio.");
        }

        if (user_id == Guid.Empty)
        {
            return DomainResult<RefreshToken>.Failure(
                "RefreshToken.UserRequired",
                "El usuario del token es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(token_hash))
        {
            return DomainResult<RefreshToken>.Failure(
                "RefreshToken.HashRequired",
                "El hash del token es obligatorio.");
        }

        if (token_hash.Length > 128)
        {
            return DomainResult<RefreshToken>.Failure(
                "RefreshToken.HashTooLong",
                "El hash del token no puede superar los 128 caracteres.");
        }

        if (expires_at_utc <= occurred_at_utc)
        {
            return DomainResult<RefreshToken>.Failure(
                "RefreshToken.ExpirationInvalid",
                "La fecha de expiración debe ser posterior a la emisión.");
        }

        return DomainResult<RefreshToken>.Success(new RefreshToken(
            household_id,
            user_id,
            token_hash,
            expires_at_utc));
    }

    public DomainResult<RefreshToken> Revoke(
        DateTimeOffset occurred_at_utc,
        string? replaced_by_token_hash = null)
    {
        if (RevokedAtUtc is not null)
        {
            return DomainResult<RefreshToken>.Success(this);
        }

        if (replaced_by_token_hash is not null && replaced_by_token_hash.Length > 128)
        {
            return DomainResult<RefreshToken>.Failure(
                "RefreshToken.ReplacementHashTooLong",
                "El hash del token de reemplazo no puede superar los 128 caracteres.");
        }

        RevokedAtUtc = occurred_at_utc;
        ReplacedByTokenHash = replaced_by_token_hash;
        MarkUpdated(occurred_at_utc);
        return DomainResult<RefreshToken>.Success(this);
    }
}
