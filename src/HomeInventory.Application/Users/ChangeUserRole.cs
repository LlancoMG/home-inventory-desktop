using HomeInventory.Application.Common;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Users;

public sealed record ChangeUserRoleCommand(Guid UserId, UserRole Role);

/// <summary>
/// Cambia el rol de una cuenta del hogar. Solo un administrador puede
/// hacerlo y el hogar nunca queda sin administradores.
/// </summary>
public sealed class ChangeUserRoleHandler
{
    public static readonly Error LastAdministrator = new(
        "User.LastAdministrator",
        "El hogar necesita al menos un administrador.",
        ErrorType.Conflict);

    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public ChangeUserRoleHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<UserAccountDto>> HandleAsync(
        ChangeUserRoleCommand command,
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

        if (user.Role == UserRole.Administrator && command.Role != UserRole.Administrator)
        {
            var administrator_count = await _db_context.UserAccounts
                .CountAsync(candidate => candidate.Role == UserRole.Administrator, cancellation_token);
            if (administrator_count <= 1)
            {
                return Result<UserAccountDto>.Failure(LastAdministrator);
            }
        }

        var change_result = user.ChangeRole(command.Role, _clock.UtcNow);
        if (!change_result.IsSuccess)
        {
            return Result<UserAccountDto>.Failure(new Error(
                change_result.Error!.Code,
                change_result.Error.Message,
                ErrorType.Validation));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<UserAccountDto>.Success(UserAccountDto.From(user));
    }
}
