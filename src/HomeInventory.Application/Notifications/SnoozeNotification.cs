using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Notifications;

public sealed record SnoozeNotificationCommand(
    Guid NotificationId,
    DateTimeOffset SnoozedUntilUtc);

/// <summary>Pospone una notificación hasta la fecha indicada.</summary>
public sealed class SnoozeNotificationHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public SnoozeNotificationHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<NotificationDto>> HandleAsync(
        SnoozeNotificationCommand command,
        CancellationToken cancellation_token = default)
    {
        if (_current_user.UserId == Guid.Empty)
        {
            return Result<NotificationDto>.Failure(NotificationErrors.NotAuthenticated);
        }

        var notification = await _db_context.Notifications
            .FirstOrDefaultAsync(
                item => item.Id == command.NotificationId &&
                    (item.UserId == null || item.UserId == _current_user.UserId),
                cancellation_token);

        if (notification is null)
        {
            return Result<NotificationDto>.Failure(NotificationErrors.NotFound);
        }

        var result = notification.Snooze(command.SnoozedUntilUtc, _clock.UtcNow);
        if (!result.IsSuccess)
        {
            return Result<NotificationDto>.Failure(
                NotificationErrors.FromDomainError(result.Error!));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<NotificationDto>.Success(NotificationMappings.ToDto(notification));
    }
}
