using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Users;

public sealed class ChangePasswordHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IPasswordHasher _password_hasher;
    private readonly IClock _clock;

    public ChangePasswordHandler(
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

    public async Task<Result> HandleAsync(
        ChangePasswordCommand command,
        CancellationToken cancellation_token = default)
    {
        var user = await _db_context.UserAccounts
            .SingleOrDefaultAsync(account => account.Id == _current_user.UserId, cancellation_token);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound);
        }

        var occurred_at_utc = _clock.UtcNow;
        if (user.IsLockedOut(occurred_at_utc))
        {
            return Result.Failure(UserErrors.LockedOut);
        }

        var current_verification = _password_hasher.Verify(
            command.CurrentPassword ?? string.Empty,
            user.PasswordHash);
        if (current_verification == PasswordVerificationResult.Failed)
        {
            return Result.Failure(UserErrors.CurrentPasswordInvalid);
        }

        var password_result = PasswordPolicy.Validate(command.NewPassword);
        if (password_result.IsFailure)
        {
            return password_result;
        }

        var change_result = user.ChangePassword(
            _password_hasher.Hash(command.NewPassword ?? string.Empty),
            occurred_at_utc);
        if (!change_result.IsSuccess)
        {
            return Result.Failure(new Error(
                change_result.Error!.Code,
                change_result.Error.Message,
                ErrorType.Validation));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }
}
