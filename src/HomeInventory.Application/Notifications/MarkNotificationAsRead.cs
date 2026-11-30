using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Notifications;

public sealed record MarkNotificationAsReadCommand(Guid NotificationId);

/// <summary>Marca como leída una notificación de la cuenta o del hogar.</summary>
public sealed class MarkNotificationAsReadHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public MarkNotificationAsReadHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<NotificationDto>> HandleAsync(
        MarkNotificationAsReadCommand command,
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

        var result = notification.MarkAsRead(_clock.UtcNow);
        if (!result.IsSuccess)
        {
            return Result<NotificationDto>.Failure(
                NotificationErrors.FromDomainError(result.Error!));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<NotificationDto>.Success(NotificationMappings.ToDto(notification));
    }
}

/// <summary>Marca como leídas todas las notificaciones activas de la cuenta.</summary>
public sealed class MarkAllNotificationsAsReadHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public MarkAllNotificationsAsReadHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<int>> HandleAsync(
        CancellationToken cancellation_token = default)
    {
        if (_current_user.UserId == Guid.Empty)
        {
            return Result<int>.Failure(NotificationErrors.NotAuthenticated);
        }

        var notifications = await _db_context.Notifications
            .Where(notification =>
                (notification.UserId == null || notification.UserId == _current_user.UserId) &&
                notification.ReadAtUtc == null &&
                notification.DismissedAtUtc == null &&
                notification.ResolvedAtUtc == null)
            .ToListAsync(cancellation_token);

        var now = _clock.UtcNow;
        foreach (var notification in notifications)
        {
            notification.MarkAsRead(now);
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<int>.Success(notifications.Count);
    }
}
