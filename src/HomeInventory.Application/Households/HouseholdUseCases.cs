using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Households;

public sealed record HouseholdDto(Guid Id, string Name, int MaxAccounts);

public sealed record HouseholdMemberDto(
    Guid Id,
    string Username,
    string DisplayName,
    DateTimeOffset? LastLoginAtUtc,
    DateTimeOffset? LockoutEndUtc,
    bool IsLockedOut,
    UserRole Role = UserRole.Editor);

public sealed record UpdateHouseholdCommand(string Name, int MaxAccounts);

public static class HouseholdErrors
{
    public static readonly Error NotFound = new("Household.NotFound", "No se encontró el hogar.", ErrorType.NotFound);
    public static readonly Error MaxAccountsBelowMembers = new(
        "Household.MaxAccountsBelowMembers",
        "El límite de cuentas no puede ser menor que la cantidad de cuentas existentes.",
        ErrorType.Conflict);
}

public sealed class GetHouseholdHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;

    public GetHouseholdHandler(IAppDbContext db_context, ICurrentUser current_user)
    {
        _db_context = db_context;
        _current_user = current_user;
    }

    public async Task<Result<HouseholdDto>> HandleAsync(CancellationToken cancellation_token = default)
    {
        var household = await _db_context.Households
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == _current_user.HouseholdId, cancellation_token);
        if (household is null)
        {
            return Result<HouseholdDto>.Failure(HouseholdErrors.NotFound);
        }

        return Result<HouseholdDto>.Success(new HouseholdDto(
            household.Id,
            household.Name,
            household.MaxAccounts));
    }
}

public sealed class ListHouseholdMembersHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public ListHouseholdMembersHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<HouseholdMemberDto>>> HandleAsync(
        CancellationToken cancellation_token = default)
    {
        var occurred_at_utc = _clock.UtcNow;
        var users = await _db_context.UserAccounts
            .AsNoTracking()
            .OrderBy(user => user.DisplayName)
            .ThenBy(user => user.Username)
            .ToListAsync(cancellation_token);

        var members = users
            .Select(user => new HouseholdMemberDto(
                user.Id,
                user.Username,
                user.DisplayName,
                user.LastLoginAtUtc,
                user.LockoutEndUtc,
                user.IsLockedOut(occurred_at_utc),
                user.Role))
            .ToList();

        return Result<IReadOnlyList<HouseholdMemberDto>>.Success(members);
    }
}

public sealed class UpdateHouseholdHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public UpdateHouseholdHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<HouseholdDto>> HandleAsync(
        UpdateHouseholdCommand command,
        CancellationToken cancellation_token = default)
    {
        if (!RolePolicy.CanManageHousehold(_current_user.Role))
        {
            return Result<HouseholdDto>.Failure(RolePolicy.AdministratorRequired);
        }

        var household = await _db_context.Households
            .SingleOrDefaultAsync(item => item.Id == _current_user.HouseholdId, cancellation_token);
        if (household is null)
        {
            return Result<HouseholdDto>.Failure(HouseholdErrors.NotFound);
        }

        var member_count = await _db_context.UserAccounts.CountAsync(cancellation_token);
        if (command.MaxAccounts < member_count)
        {
            return Result<HouseholdDto>.Failure(HouseholdErrors.MaxAccountsBelowMembers);
        }

        var update_result = household.UpdateSettings(
            command.Name,
            command.MaxAccounts,
            _clock.UtcNow);
        if (!update_result.IsSuccess)
        {
            return Result<HouseholdDto>.Failure(new Error(
                update_result.Error!.Code,
                update_result.Error.Message,
                ErrorType.Validation));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<HouseholdDto>.Success(new HouseholdDto(
            household.Id,
            household.Name,
            household.MaxAccounts));
    }
}
