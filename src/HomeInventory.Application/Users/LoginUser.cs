using HomeInventory.Application.Common;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Users;

public sealed class LoginHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IPasswordHasher _password_hasher;
    private readonly IClock _clock;

    public LoginHandler(
        IAppDbContext db_context,
        IPasswordHasher password_hasher,
        IClock clock)
    {
        _db_context = db_context;
        _password_hasher = password_hasher;
        _clock = clock;
    }

    public async Task<Result<UserAccountDto>> HandleAsync(
        LoginCommand command,
        CancellationToken cancellation_token = default)
    {
        var normalized_username = UserAccount.NormalizeUsername(command.Username ?? string.Empty);
        if (string.IsNullOrWhiteSpace(normalized_username))
        {
            return Result<UserAccountDto>.Failure(UserErrors.InvalidCredentials);
        }

        var user = await _db_context.UserAccounts
            .SingleOrDefaultAsync(account => account.NormalizedUsername == normalized_username, cancellation_token);
        if (user is null)
        {
            return Result<UserAccountDto>.Failure(UserErrors.InvalidCredentials);
        }

        var occurred_at_utc = _clock.UtcNow;
        if (user.IsLockedOut(occurred_at_utc))
        {
            return Result<UserAccountDto>.Failure(UserErrors.LockedOut);
        }

        var verification = _password_hasher.Verify(command.Password ?? string.Empty, user.PasswordHash);
        if (verification == PasswordVerificationResult.Failed)
        {
            user.RecordFailedLogin(
                occurred_at_utc,
                IdentityPolicy.max_failed_attempts,
                IdentityPolicy.lockout_duration);
            await _db_context.SaveChangesAsync(cancellation_token);

            return Result<UserAccountDto>.Failure(
                user.IsLockedOut(occurred_at_utc) ? UserErrors.LockedOut : UserErrors.InvalidCredentials);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            var rehash_result = user.ChangePassword(
                _password_hasher.Hash(command.Password ?? string.Empty),
                occurred_at_utc);
            if (!rehash_result.IsSuccess)
            {
                return Result<UserAccountDto>.Failure(new Error(
                    rehash_result.Error!.Code,
                    rehash_result.Error.Message,
                    ErrorType.Validation));
            }
        }

        user.RecordSuccessfulLogin(occurred_at_utc);
        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<UserAccountDto>.Success(UserAccountDto.From(user));
    }
}
