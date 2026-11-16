using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Users;

public sealed record UserPreferencesDto(
    ThemeMode Theme,
    string Language,
    UnitOfMeasure DefaultUnit);

public sealed record UpdatePreferencesCommand(
    ThemeMode Theme,
    string Language,
    UnitOfMeasure DefaultUnit);

public sealed class GetPreferencesHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;

    public GetPreferencesHandler(IAppDbContext db_context, ICurrentUser current_user)
    {
        _db_context = db_context;
        _current_user = current_user;
    }

    public async Task<Result<UserPreferencesDto>> HandleAsync(
        CancellationToken cancellation_token = default)
    {
        if (_current_user.UserId == Guid.Empty)
        {
            return Result<UserPreferencesDto>.Failure(UserErrors.NotAuthenticated);
        }

        var preference = await _db_context.UserPreferences
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserId == _current_user.UserId, cancellation_token);

        return Result<UserPreferencesDto>.Success(preference is null
            ? new UserPreferencesDto(
                UserPreference.default_theme,
                UserPreference.default_language,
                UserPreference.default_unit)
            : new UserPreferencesDto(
                preference.Theme,
                preference.Language,
                preference.DefaultUnit));
    }
}

public sealed class UpdatePreferencesHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public UpdatePreferencesHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<UserPreferencesDto>> HandleAsync(
        UpdatePreferencesCommand command,
        CancellationToken cancellation_token = default)
    {
        if (_current_user.UserId == Guid.Empty)
        {
            return Result<UserPreferencesDto>.Failure(UserErrors.NotAuthenticated);
        }

        var preference = await _db_context.UserPreferences
            .SingleOrDefaultAsync(item => item.UserId == _current_user.UserId, cancellation_token);
        if (preference is null)
        {
            var create_result = UserPreference.Create(
                _current_user.HouseholdId,
                _current_user.UserId,
                command.Theme,
                command.Language,
                command.DefaultUnit);
            if (!create_result.IsSuccess)
            {
                return Result<UserPreferencesDto>.Failure(new Error(
                    create_result.Error!.Code,
                    create_result.Error.Message,
                    ErrorType.Validation));
            }

            preference = create_result.Value!;
            _db_context.UserPreferences.Add(preference);
        }
        else
        {
            var update_result = preference.Update(
                command.Theme,
                command.Language,
                command.DefaultUnit,
                _clock.UtcNow);
            if (!update_result.IsSuccess)
            {
                return Result<UserPreferencesDto>.Failure(new Error(
                    update_result.Error!.Code,
                    update_result.Error.Message,
                    ErrorType.Validation));
            }
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<UserPreferencesDto>.Success(new UserPreferencesDto(
            preference.Theme,
            preference.Language,
            preference.DefaultUnit));
    }
}
