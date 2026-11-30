using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Notifications;

public sealed record DismissNotificationCommand(Guid NotificationId);

/// <summary>Descarta una notificación para que no vuelva a la bandeja.</summary>
public sealed class DismissNotificationHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public DismissNotificationHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<NotificationDto>> HandleAsync(
        DismissNotificationCommand command,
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

        notification.Dismiss(_clock.UtcNow);
        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<NotificationDto>.Success(NotificationMappings.ToDto(notification));
    }
}
