using HomeInventory.Application.Common;
using HomeInventory.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Notifications;

public sealed record AlertSettingsDto(
    int ExpiryAlertDays,
    int WarrantyAlertDays,
    int LoanDueSoonDays);

public sealed record UpdateAlertSettingsCommand(
    int ExpiryAlertDays,
    int WarrantyAlertDays,
    int LoanDueSoonDays);

/// <summary>
/// Devuelve los umbrales del hogar actual. Si todavía no se guardó una fila,
/// se usan los valores por defecto sin crear registros.
/// </summary>
public sealed class GetAlertSettingsHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;

    public GetAlertSettingsHandler(IAppDbContext db_context, ICurrentUser current_user)
    {
        _db_context = db_context;
        _current_user = current_user;
    }

    public async Task<Result<AlertSettingsDto>> HandleAsync(
        CancellationToken cancellation_token = default)
    {
        if (_current_user.UserId == Guid.Empty)
        {
            return Result<AlertSettingsDto>.Failure(AlertSettingsErrors.NotAuthenticated);
        }

        var settings = await _db_context.AlertSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.HouseholdId == _db_context.HouseholdId,
                cancellation_token);

        return Result<AlertSettingsDto>.Success(settings is null
            ? new AlertSettingsDto(
                AlertSettings.default_expiry_alert_days,
                AlertSettings.default_warranty_alert_days,
                AlertSettings.default_loan_due_soon_days)
            : new AlertSettingsDto(
                settings.ExpiryAlertDays,
                settings.WarrantyAlertDays,
                settings.LoanDueSoonDays));
    }
}

/// <summary>
/// Guarda los umbrales del hogar. La primera actualización crea la fila y las
/// siguientes la modifican, de modo que existe como máximo una por hogar.
/// </summary>
public sealed class UpdateAlertSettingsHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public UpdateAlertSettingsHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<AlertSettingsDto>> HandleAsync(
        UpdateAlertSettingsCommand command,
        CancellationToken cancellation_token = default)
    {
        if (_current_user.UserId == Guid.Empty)
        {
            return Result<AlertSettingsDto>.Failure(AlertSettingsErrors.NotAuthenticated);
        }

        var settings = await _db_context.AlertSettings
            .SingleOrDefaultAsync(
                item => item.HouseholdId == _db_context.HouseholdId,
                cancellation_token);
        if (settings is null)
        {
            var create_result = AlertSettings.Create(
                _db_context.HouseholdId,
                command.ExpiryAlertDays,
                command.WarrantyAlertDays,
                command.LoanDueSoonDays);
            if (!create_result.IsSuccess)
            {
                return Result<AlertSettingsDto>.Failure(
                    AlertSettingsErrors.FromDomainError(create_result.Error!));
            }

            settings = create_result.Value!;
            await _db_context.AlertSettings.AddAsync(settings, cancellation_token);
        }
        else
        {
            var update_result = settings.Update(
                command.ExpiryAlertDays,
                command.WarrantyAlertDays,
                command.LoanDueSoonDays,
                _clock.UtcNow);
            if (!update_result.IsSuccess)
            {
                return Result<AlertSettingsDto>.Failure(
                    AlertSettingsErrors.FromDomainError(update_result.Error!));
            }
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<AlertSettingsDto>.Success(new AlertSettingsDto(
            settings.ExpiryAlertDays,
            settings.WarrantyAlertDays,
            settings.LoanDueSoonDays));
    }
}
