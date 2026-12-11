using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Users;

/// <summary>
/// Cambios que un administrador hace al perfil de otra cuenta. <c>DisplayName</c>
/// nulo lo deja igual; <c>NewPassword</c> nulo o vacío no toca la contraseña.
/// </summary>
public sealed record UpdateUserProfileCommand(Guid UserId, string? DisplayName, string? NewPassword);

/// <summary>
/// Un administrador corrige el nombre visible o restablece la contraseña de una
/// cuenta del hogar. No cambia el rol, así que nunca deja al hogar sin
/// administradores. La auditoría anota el cambio sin el valor de la contraseña.
/// </summary>
public sealed class UpdateUserProfileHandler
{
    public static readonly Error OwnPasswordReset = new(
        "User.OwnPasswordReset",
        "Para cambiar tu propia contraseña usa «Cambiar contraseña» en tu cuenta: pide la actual.",
        ErrorType.Validation);

    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IPasswordHasher _password_hasher;
    private readonly IClock _clock;

    public UpdateUserProfileHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IPasswordHasher password_hasher,
        IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _password_hasher = password_hasher;
        _clock = clock;
    }

    public async Task<Result<UserAccountDto>> HandleAsync(
        UpdateUserProfileCommand command,
        CancellationToken cancellation_token = default)
    {
        if (!RolePolicy.CanManageHousehold(_current_user.Role))
        {
            return Result<UserAccountDto>.Failure(RolePolicy.AdministratorRequired);
        }

        var user = await _db_context.UserAccounts
            .SingleOrDefaultAsync(candidate => candidate.Id == command.UserId, cancellation_token);
        if (user is null)
        {
            return Result<UserAccountDto>.Failure(UserErrors.NotFound);
        }

        var occurred_at_utc = _clock.UtcNow;
        if (command.DisplayName is not null)
        {
            var name_result = user.ChangeDisplayName(command.DisplayName, occurred_at_utc);
            if (!name_result.IsSuccess)
            {
                return Result<UserAccountDto>.Failure(new Error(
                    name_result.Error!.Code,
                    name_result.Error.Message,
                    ErrorType.Validation));
            }
        }

        if (!string.IsNullOrEmpty(command.NewPassword))
        {
            var password_error = ResetPassword(user, command.NewPassword, occurred_at_utc);
            if (password_error is not null)
            {
                return Result<UserAccountDto>.Failure(password_error);
            }
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<UserAccountDto>.Success(UserAccountDto.From(user));
    }

    // El restablecimiento no pide la contraseña anterior: por eso no sirve para la
    // propia cuenta, que debe pasar por ChangePasswordHandler.
    private Error? ResetPassword(Domain.Users.UserAccount user, string new_password, DateTimeOffset occurred_at_utc)
    {
        if (user.Id == _current_user.UserId)
        {
            return OwnPasswordReset;
        }

        var password_result = PasswordPolicy.Validate(new_password);
        if (password_result.IsFailure)
        {
            return password_result.Error;
        }

        // ChangePassword también quita el bloqueo por intentos fallidos.
        var change_result = user.ChangePassword(_password_hasher.Hash(new_password), occurred_at_utc);
        return change_result.IsSuccess
            ? null
            : new Error(change_result.Error!.Code, change_result.Error.Message, ErrorType.Validation);
    }
}
