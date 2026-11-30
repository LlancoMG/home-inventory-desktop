using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Notifications;

public sealed record ListNotificationsQuery(
    bool OnlyUnread = false,
    DateTimeOffset? Since = null);

/// <summary>
/// Devuelve los avisos visibles para la cuenta actual: los dirigidos a ella y
/// los del hogar. Excluye descartados, resueltos y pospuestos hasta una fecha
/// futura; primero los más graves y luego los más recientes.
/// </summary>
public sealed class ListNotificationsHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public ListNotificationsHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<NotificationDto>>> HandleAsync(
        ListNotificationsQuery query,
        CancellationToken cancellation_token = default)
    {
        if (_current_user.UserId == Guid.Empty)
        {
            return Result<IReadOnlyList<NotificationDto>>.Failure(NotificationErrors.NotAuthenticated);
        }

        var notifications = await _db_context.Notifications
            .AsNoTracking()
            .Where(notification =>
                notification.UserId == null || notification.UserId == _current_user.UserId)
            .ToListAsync(cancellation_token);

        var now = _clock.UtcNow;
        var result = notifications
            .Where(notification => notification.IsVisibleAt(now))
            .Where(notification => !query.OnlyUnread || !notification.IsRead)
            .Where(notification => query.Since is null || notification.CreatedAtUtc > query.Since)
            .OrderByDescending(notification => notification.Severity)
            .ThenByDescending(notification => notification.CreatedAtUtc)
            .Select(NotificationMappings.ToDto)
            .ToList();

        return Result<IReadOnlyList<NotificationDto>>.Success(result);
    }
}
