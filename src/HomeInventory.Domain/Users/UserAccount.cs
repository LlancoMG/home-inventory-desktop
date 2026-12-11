using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Users;

/// <summary>
/// Cuenta de usuario de un hogar. El hash de contraseña lo produce la capa de
/// infraestructura; el dominio solo conserva el valor y aplica el bloqueo.
/// </summary>
public sealed class UserAccount : Entity
{
    private UserAccount() : base()
    {
        Username = string.Empty;
        NormalizedUsername = string.Empty;
        DisplayName = string.Empty;
        PasswordHash = string.Empty;
    }

    private UserAccount(
        Guid household_id,
        string username,
        string normalized_username,
        string display_name,
        string password_hash,
        DateTimeOffset occurred_at_utc) : base(household_id)
    {
        Username = username;
        NormalizedUsername = normalized_username;
        DisplayName = display_name;
        PasswordHash = password_hash;
        PasswordChangedAtUtc = occurred_at_utc;
    }

    public string Username { get; private set; }

    public string NormalizedUsername { get; private set; }

    public string DisplayName { get; private set; }

    public string PasswordHash { get; private set; }

    public int FailedLoginAttempts { get; private set; }

    public DateTimeOffset? LockoutEndUtc { get; private set; }

    public DateTimeOffset? LastLoginAtUtc { get; private set; }

    public DateTimeOffset? PasswordChangedAtUtc { get; private set; }

    public UserRole Role { get; private set; } = UserRole.Editor;

    public static DomainResult<UserAccount> Create(
        Guid household_id,
        string username,
        string? display_name,
        string password_hash,
        DateTimeOffset occurred_at_utc,
        UserRole role = UserRole.Editor)
    {
        if (!Enum.IsDefined(role))
        {
            return DomainResult<UserAccount>.Failure("User.RoleInvalid", "El rol no es válido.");
        }

        if (household_id == Guid.Empty)
        {
            return DomainResult<UserAccount>.Failure("User.HouseholdRequired", "El hogar es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(username))
        {
            return DomainResult<UserAccount>.Failure("User.UsernameRequired", "El nombre de usuario es obligatorio.");
        }

        var trimmed_username = username.Trim();
        if (trimmed_username.Length < 3)
        {
            return DomainResult<UserAccount>.Failure("User.UsernameTooShort", "El nombre de usuario debe tener al menos 3 caracteres.");
        }

        if (trimmed_username.Length > 100)
        {
            return DomainResult<UserAccount>.Failure("User.UsernameTooLong", "El nombre de usuario no puede superar los 100 caracteres.");
        }

        if (string.IsNullOrWhiteSpace(password_hash))
        {
            return DomainResult<UserAccount>.Failure("User.PasswordHashRequired", "El hash de la contraseña es obligatorio.");
        }

        var final_display_name = string.IsNullOrWhiteSpace(display_name)
            ? trimmed_username
            : display_name.Trim();

        if (final_display_name.Length > 200)
        {
            return DomainResult<UserAccount>.Failure("User.DisplayNameTooLong", "El nombre visible no puede superar los 200 caracteres.");
        }

        return DomainResult<UserAccount>.Success(new UserAccount(
            household_id,
            trimmed_username,
            NormalizeUsername(trimmed_username),
            final_display_name,
            password_hash,
            occurred_at_utc)
        {
            Role = role
        });
    }

    public DomainResult<UserAccount> ChangeRole(UserRole role, DateTimeOffset occurred_at_utc)
    {
        if (!Enum.IsDefined(role))
        {
            return DomainResult<UserAccount>.Failure("User.RoleInvalid", "El rol no es válido.");
        }

        Role = role;
        MarkUpdated(occurred_at_utc);
        return DomainResult<UserAccount>.Success(this);
    }

    /// <summary>
    /// Cambia el nombre visible. Vacío vuelve a mostrar el nombre de usuario,
    /// como al crear la cuenta.
    /// </summary>
    public DomainResult<UserAccount> ChangeDisplayName(string? display_name, DateTimeOffset occurred_at_utc)
    {
        var final_display_name = string.IsNullOrWhiteSpace(display_name)
            ? Username
            : display_name.Trim();

        if (final_display_name.Length > 200)
        {
            return DomainResult<UserAccount>.Failure("User.DisplayNameTooLong", "El nombre visible no puede superar los 200 caracteres.");
        }

        if (string.Equals(final_display_name, DisplayName, StringComparison.Ordinal))
        {
            return DomainResult<UserAccount>.Success(this);
        }

        DisplayName = final_display_name;
        MarkUpdated(occurred_at_utc);
        return DomainResult<UserAccount>.Success(this);
    }

    public bool IsLockedOut(DateTimeOffset occurred_at_utc) =>
        LockoutEndUtc is DateTimeOffset lockout_end && lockout_end > occurred_at_utc;

    /// <summary>
    /// Registra un intento fallido y activa el bloqueo al alcanzar el máximo.
    /// Si el bloqueo anterior ya venció, el contador se reinicia.
    /// </summary>
    public void RecordFailedLogin(
        DateTimeOffset occurred_at_utc,
        int max_failed_attempts,
        TimeSpan lockout_duration)
    {
        if (max_failed_attempts <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(max_failed_attempts));
        }

        if (lockout_duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lockout_duration));
        }

        if (IsLockedOut(occurred_at_utc))
        {
            return;
        }

        if (LockoutEndUtc is not null)
        {
            FailedLoginAttempts = 0;
            LockoutEndUtc = null;
        }

        FailedLoginAttempts++;
        if (FailedLoginAttempts >= max_failed_attempts)
        {
            LockoutEndUtc = occurred_at_utc.Add(lockout_duration);
        }

        MarkUpdated(occurred_at_utc);
    }

    public void RecordSuccessfulLogin(DateTimeOffset occurred_at_utc)
    {
        FailedLoginAttempts = 0;
        LockoutEndUtc = null;
        LastLoginAtUtc = occurred_at_utc;
        MarkUpdated(occurred_at_utc);
    }

    public DomainResult<UserAccount> ChangePassword(string password_hash, DateTimeOffset occurred_at_utc)
    {
        if (string.IsNullOrWhiteSpace(password_hash))
        {
            return DomainResult<UserAccount>.Failure("User.PasswordHashRequired", "El hash de la contraseña es obligatorio.");
        }

        PasswordHash = password_hash;
        PasswordChangedAtUtc = occurred_at_utc;
        FailedLoginAttempts = 0;
        LockoutEndUtc = null;
        MarkUpdated(occurred_at_utc);
        return DomainResult<UserAccount>.Success(this);
    }

    public static string NormalizeUsername(string username) =>
        username.Trim().ToUpperInvariant();
}
