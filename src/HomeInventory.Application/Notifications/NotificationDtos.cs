using HomeInventory.Application.Common;
using HomeInventory.Domain.Notifications;

namespace HomeInventory.Application.Notifications;

public sealed record NotificationDto(
    Guid Id,
    Guid? UserId,
    NotificationType Type,
    NotificationSeverity Severity,
    string Title,
    string Message,
    string EntityType,
    Guid? EntityId,
    string DedupeKey,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadAtUtc,
    DateTimeOffset? SnoozedUntilUtc,
    DateTimeOffset? DismissedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    long Version)
{
    public bool IsRead => ReadAtUtc is not null;
}

internal static class NotificationMappings
{
    public static NotificationDto ToDto(Notification notification) =>
        new(
            notification.Id,
            notification.UserId,
            notification.Type,
            notification.Severity,
            notification.Title,
            notification.Message,
            notification.EntityType,
            notification.EntityId,
            notification.DedupeKey,
            notification.CreatedAtUtc,
            notification.ReadAtUtc,
            notification.SnoozedUntilUtc,
            notification.DismissedAtUtc,
            notification.ResolvedAtUtc,
            notification.Version);
}
