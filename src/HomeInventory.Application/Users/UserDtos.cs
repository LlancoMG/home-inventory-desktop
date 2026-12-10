using HomeInventory.Application.Common;
using HomeInventory.Domain.Users;

namespace HomeInventory.Application.Users;

public sealed record UserAccountDto(
    Guid Id,
    Guid HouseholdId,
    string Username,
    string DisplayName,
    DateTimeOffset? LockoutEndUtc,
    DateTimeOffset? LastLoginAtUtc,
    UserRole Role = UserRole.Editor)
{
    public static UserAccountDto From(UserAccount user) => new(
        user.Id,
        user.HouseholdId,
        user.Username,
        user.DisplayName,
        user.LockoutEndUtc,
        user.LastLoginAtUtc,
        user.Role);
}

/// <summary>
/// Alta de una cuenta. <c>Role</c> solo lo elige un administrador que crea la
/// cuenta para otra persona; sin él rige la regla habitual (primera cuenta
/// Administrador, las siguientes Editor).
/// </summary>
public sealed record RegisterUserCommand(string Username, string? DisplayName, string Password, UserRole? Role = null);

public sealed record LoginCommand(string Username, string Password);

public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword);

public static class UserErrors
{
    public static readonly Error NotFound = new("User.NotFound", "No se encontró la cuenta.", ErrorType.NotFound);
    public static readonly Error UsernameAlreadyExists = new("User.UsernameAlreadyExists", "Ya existe una cuenta con ese nombre de usuario.", ErrorType.Conflict);
    public static readonly Error AccountLimitReached = new("User.AccountLimitReached", "El hogar alcanzó el límite de cuentas configurado.", ErrorType.Conflict);
    public static readonly Error PasswordRequired = new("User.PasswordRequired", "La contraseña es obligatoria.", ErrorType.Validation);
    public static readonly Error PasswordTooShort = new("User.PasswordTooShort", "La contraseña debe tener al menos 8 caracteres.", ErrorType.Validation);
    public static readonly Error PasswordTooLong = new("User.PasswordTooLong", "La contraseña no puede superar los 128 caracteres.", ErrorType.Validation);
    public static readonly Error PasswordTooWeak = new("User.PasswordTooWeak", "La contraseña debe incluir al menos una letra y un número.", ErrorType.Validation);
    public static readonly Error InvalidCredentials = new("User.InvalidCredentials", "Usuario o contraseña incorrectos.", ErrorType.Unauthorized);
    public static readonly Error NotAuthenticated = new("User.NotAuthenticated", "Debes iniciar sesión para continuar.", ErrorType.Unauthorized);
    public static readonly Error LockedOut = new("User.LockedOut", "La cuenta está bloqueada temporalmente. Intenta de nuevo más tarde.", ErrorType.Unauthorized);
    public static readonly Error CurrentPasswordInvalid = new("User.CurrentPasswordInvalid", "La contraseña actual no es correcta.", ErrorType.Unauthorized);
}

public static class PasswordPolicy
{
    public const int minimum_password_length = 8;
    public const int maximum_password_length = 128;

    public static Result Validate(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            return Result.Failure(UserErrors.PasswordRequired);
        }

        if (password.Length < minimum_password_length)
        {
            return Result.Failure(UserErrors.PasswordTooShort);
        }

        if (password.Length > maximum_password_length)
        {
            return Result.Failure(UserErrors.PasswordTooLong);
        }

        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
        {
            return Result.Failure(UserErrors.PasswordTooWeak);
        }

        return Result.Success();
    }
}

public static class IdentityPolicy
{
    public const int max_failed_attempts = 5;
    public static readonly TimeSpan lockout_duration = TimeSpan.FromMinutes(15);
}
