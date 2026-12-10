using HomeInventory.Application.Common;
using HomeInventory.Application.Households;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Users;

public sealed class RegisterUserHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IPasswordHasher _password_hasher;
    private readonly IClock _clock;

    public RegisterUserHandler(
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
        RegisterUserCommand command,
        CancellationToken cancellation_token = default)
    {
        // Elegir el rol de la cuenta nueva es crearla para otra persona: solo un administrador.
        if (command.Role is not null && !RolePolicy.CanManageHousehold(_current_user.Role))
        {
            return Result<UserAccountDto>.Failure(RolePolicy.AdministratorRequired);
        }

        var password_result = PasswordPolicy.Validate(command.Password);
        if (password_result.IsFailure)
        {
            return Result<UserAccountDto>.Failure(password_result.Error!);
        }

        var household = await _db_context.Households
            .SingleOrDefaultAsync(item => item.Id == _current_user.HouseholdId, cancellation_token);
        if (household is null)
        {
            return Result<UserAccountDto>.Failure(HouseholdErrors.NotFound);
        }

        var account_count = await _db_context.UserAccounts.CountAsync(cancellation_token);
        if (!household.CanAddAccount(account_count))
        {
            return Result<UserAccountDto>.Failure(UserErrors.AccountLimitReached);
        }

        var normalized_username = UserAccount.NormalizeUsername(command.Username ?? string.Empty);
        if (string.IsNullOrWhiteSpace(normalized_username))
        {
            return Result<UserAccountDto>.Failure(new Error(
                "User.UsernameRequired",
                "El nombre de usuario es obligatorio.",
                ErrorType.Validation));
        }

        var already_exists = await _db_context.UserAccounts
            .AnyAsync(user => user.NormalizedUsername == normalized_username, cancellation_token);
        if (already_exists)
        {
            return Result<UserAccountDto>.Failure(UserErrors.UsernameAlreadyExists);
        }

        var create_result = UserAccount.Create(
            _current_user.HouseholdId,
            command.Username!,
            command.DisplayName,
            _password_hasher.Hash(command.Password),
            _clock.UtcNow,
            // La primera cuenta del hogar lo administra; las siguientes editan.
            command.Role ?? (account_count == 0 ? UserRole.Administrator : UserRole.Editor));

        if (!create_result.IsSuccess)
        {
            return Result<UserAccountDto>.Failure(new Error(
                create_result.Error!.Code,
                create_result.Error.Message,
                ErrorType.Validation));
        }

        var user = create_result.Value!;
        _db_context.UserAccounts.Add(user);
        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<UserAccountDto>.Success(UserAccountDto.From(user));
    }
}
