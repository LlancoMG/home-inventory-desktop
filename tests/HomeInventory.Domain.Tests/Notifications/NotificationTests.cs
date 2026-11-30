using HomeInventory.Domain.Common;
using HomeInventory.Domain.Notifications;

namespace HomeInventory.Domain.Tests.Notifications;

public sealed class NotificationTests
{
    private static readonly Guid household_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000101");
    private static readonly Guid user_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000102");
    private static readonly Guid entity_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000103");
    private static readonly DateTimeOffset now = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidNotification_StartsUnreadAndVisible()
    {
        var result = CreateNotification();

        Assert.True(result.IsSuccess);
        var notification = result.Value!;
        Assert.Equal(NotificationType.LowStock, notification.Type);
        Assert.Equal(NotificationSeverity.Warning, notification.Severity);
        Assert.Equal("Stock bajo", notification.Title);
        Assert.Equal("Quedan pocas unidades.", notification.Message);
        Assert.Equal("Item", notification.EntityType);
        Assert.Equal(entity_id, notification.EntityId);
        Assert.Equal("low-stock:item:2026-11-12", notification.DedupeKey);
        Assert.Null(notification.UserId);
        Assert.False(notification.IsRead);
        Assert.False(notification.IsDismissed);
        Assert.False(notification.IsResolved);
        Assert.True(notification.IsVisibleAt(now));
    }

    [Fact]
    public void Create_TrimsTextFields()
    {
        var result = Notification.Create(
            household_id,
            NotificationType.LowStock,
            NotificationSeverity.Warning,
            "  Stock bajo  ",
            "  Quedan pocas unidades.  ",
            "  Item  ",
            entity_id,
            "  low-stock:item:periodo  ",
            user_id);

        Assert.True(result.IsSuccess);
        var notification = result.Value!;
        Assert.Equal("Stock bajo", notification.Title);
        Assert.Equal("Quedan pocas unidades.", notification.Message);
        Assert.Equal("Item", notification.EntityType);
        Assert.Equal("low-stock:item:periodo", notification.DedupeKey);
        Assert.Equal(user_id, notification.UserId);
    }

    [Fact]
    public void Create_WithoutHousehold_Fails()
    {
        var result = Notification.Create(
            Guid.Empty,
            NotificationType.LowStock,
            NotificationSeverity.Warning,
            "Título",
            "Mensaje",
            "Item",
            entity_id,
            "clave");

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.HouseholdRequired", result.Error!.Code);
    }

    [Fact]
    public void Create_WithUndefinedType_Fails()
    {
        var result = Notification.Create(
            household_id,
            (NotificationType)99,
            NotificationSeverity.Warning,
            "Título",
            "Mensaje",
            "Item",
            entity_id,
            "clave");

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.InvalidType", result.Error!.Code);
    }

    [Fact]
    public void Create_WithUndefinedSeverity_Fails()
    {
        var result = Notification.Create(
            household_id,
            NotificationType.LowStock,
            (NotificationSeverity)99,
            "Título",
            "Mensaje",
            "Item",
            entity_id,
            "clave");

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.InvalidSeverity", result.Error!.Code);
    }

    [Fact]
    public void Create_WithEmptyUser_Fails()
    {
        var result = Notification.Create(
            household_id,
            NotificationType.LowStock,
            NotificationSeverity.Warning,
            "Título",
            "Mensaje",
            "Item",
            entity_id,
            "clave",
            Guid.Empty);

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.InvalidUser", result.Error!.Code);
    }

    [Theory]
    [InlineData("", "Mensaje", "Item", "clave", "Notification.TitleRequired")]
    [InlineData("Título", " ", "Item", "clave", "Notification.MessageRequired")]
    [InlineData("Título", "Mensaje", "", "clave", "Notification.EntityTypeRequired")]
    [InlineData("Título", "Mensaje", "Item", "  ", "Notification.DedupeKeyRequired")]
    public void Create_WithMissingField_Fails(
        string title,
        string message,
        string entity_type,
        string dedupe_key,
        string expected_code)
    {
        var result = Notification.Create(
            household_id,
            NotificationType.LowStock,
            NotificationSeverity.Warning,
            title,
            message,
            entity_type,
            entity_id,
            dedupe_key);

        Assert.False(result.IsSuccess);
        Assert.Equal(expected_code, result.Error!.Code);
    }

    [Theory]
    [InlineData(NotificationType.ExpiryApproaching, NotificationSeverity.Warning)]
    [InlineData(NotificationType.Expired, NotificationSeverity.Critical)]
    [InlineData(NotificationType.LowStock, NotificationSeverity.Warning)]
    [InlineData(NotificationType.OutOfStock, NotificationSeverity.Critical)]
    [InlineData(NotificationType.WarrantyExpiring, NotificationSeverity.Info)]
    [InlineData(NotificationType.LoanOverdue, NotificationSeverity.Warning)]
    [InlineData(NotificationType.LoanDueSoon, NotificationSeverity.Info)]
    [InlineData(NotificationType.ChangedByOther, NotificationSeverity.Info)]
    public void DefaultSeverityFor_MatchesTheDocumentedTable(
        NotificationType type,
        NotificationSeverity expected)
    {
        Assert.Equal(expected, Notification.DefaultSeverityFor(type));
    }

    [Fact]
    public void MarkAsRead_SetsTheTimestampAndVersion()
    {
        var notification = CreateNotification().Value!;
        var original_version = notification.Version;

        var result = notification.MarkAsRead(now);

        Assert.True(result.IsSuccess);
        Assert.True(notification.IsRead);
        Assert.Equal(now, notification.ReadAtUtc);
        Assert.Equal(original_version + 1, notification.Version);
    }

    [Fact]
    public void MarkAsRead_Twice_IsIdempotent()
    {
        var notification = CreateNotification().Value!;
        notification.MarkAsRead(now);
        var version_after_first_read = notification.Version;

        var result = notification.MarkAsRead(now.AddMinutes(5));

        Assert.True(result.IsSuccess);
        Assert.Equal(now, notification.ReadAtUtc);
        Assert.Equal(version_after_first_read, notification.Version);
    }

    [Fact]
    public void MarkAsRead_DismissedNotification_Fails()
    {
        var notification = CreateNotification().Value!;
        notification.Dismiss(now);

        var result = notification.MarkAsRead(now.AddMinutes(1));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotActive", result.Error!.Code);
    }

    [Fact]
    public void Snooze_FutureDate_HidesUntilThen()
    {
        var notification = CreateNotification().Value!;
        var until = now.AddDays(2);
        var original_version = notification.Version;

        var result = notification.Snooze(until, now);

        Assert.True(result.IsSuccess);
        Assert.Equal(until, notification.SnoozedUntilUtc);
        Assert.False(notification.IsVisibleAt(now));
        Assert.False(notification.IsVisibleAt(until.AddMinutes(-1)));
        Assert.True(notification.IsVisibleAt(until));
        Assert.Equal(original_version + 1, notification.Version);
    }

    [Fact]
    public void Snooze_ReadNotification_KeepsItRead()
    {
        var notification = CreateNotification().Value!;
        notification.MarkAsRead(now);

        notification.Snooze(now.AddDays(1), now);

        Assert.True(notification.IsRead);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Snooze_DateNotInTheFuture_Fails(int days)
    {
        var notification = CreateNotification().Value!;

        var result = notification.Snooze(now.AddDays(days), now);

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.InvalidSnooze", result.Error!.Code);
        Assert.Null(notification.SnoozedUntilUtc);
    }

    [Fact]
    public void Dismiss_SetsTheTimestampAndHidesTheNotification()
    {
        var notification = CreateNotification().Value!;
        var original_version = notification.Version;

        var result = notification.Dismiss(now);

        Assert.True(result.IsSuccess);
        Assert.True(notification.IsDismissed);
        Assert.Equal(now, notification.DismissedAtUtc);
        Assert.False(notification.IsVisibleAt(now));
        Assert.Equal(original_version + 1, notification.Version);
    }

    [Fact]
    public void Dismiss_Twice_IsIdempotent()
    {
        var notification = CreateNotification().Value!;
        notification.Dismiss(now);
        var version_after_first_dismiss = notification.Version;

        var result = notification.Dismiss(now.AddMinutes(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(now, notification.DismissedAtUtc);
        Assert.Equal(version_after_first_dismiss, notification.Version);
    }

    [Fact]
    public void Dismiss_ClearsTheSnooze()
    {
        var notification = CreateNotification().Value!;
        notification.Snooze(now.AddDays(1), now);

        notification.Dismiss(now);

        Assert.Null(notification.SnoozedUntilUtc);
    }

    [Fact]
    public void Resolve_HidesTheNotificationAndIsIdempotent()
    {
        var notification = CreateNotification().Value!;
        var original_version = notification.Version;

        var first = notification.Resolve(now);
        var version_after_resolve = notification.Version;
        var second = notification.Resolve(now.AddMinutes(1));

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.True(notification.IsResolved);
        Assert.Equal(now, notification.ResolvedAtUtc);
        Assert.False(notification.IsVisibleAt(now));
        Assert.Equal(original_version + 1, version_after_resolve);
        Assert.Equal(version_after_resolve, notification.Version);
    }

    [Fact]
    public void Resolve_DismissedNotification_KeepsBothTimestamps()
    {
        var notification = CreateNotification().Value!;
        notification.Dismiss(now);

        var result = notification.Resolve(now.AddMinutes(1));

        Assert.True(result.IsSuccess);
        Assert.True(notification.IsDismissed);
        Assert.True(notification.IsResolved);
    }

    [Fact]
    public void Reopen_ResolvedNotification_ClearsTheResolutionAndMakesItVisible()
    {
        var notification = CreateNotification().Value!;
        notification.MarkAsRead(now);
        notification.Resolve(now);
        var version_after_resolve = notification.Version;

        var result = notification.Reopen(now.AddMinutes(5));

        Assert.True(result.IsSuccess);
        Assert.False(notification.IsResolved);
        Assert.Null(notification.ResolvedAtUtc);
        Assert.False(notification.IsRead);
        Assert.Null(notification.ReadAtUtc);
        Assert.Null(notification.SnoozedUntilUtc);
        Assert.True(notification.IsVisibleAt(now.AddMinutes(5)));
        Assert.Equal(version_after_resolve + 1, notification.Version);
    }

    [Fact]
    public void Reopen_ActiveNotification_IsIdempotent()
    {
        var notification = CreateNotification().Value!;
        var original_version = notification.Version;

        var result = notification.Reopen(now);

        Assert.True(result.IsSuccess);
        Assert.Equal(original_version, notification.Version);
        Assert.True(notification.IsVisibleAt(now));
    }

    [Fact]
    public void Reopen_DismissedNotification_Fails()
    {
        var notification = CreateNotification().Value!;
        notification.Dismiss(now);

        var result = notification.Reopen(now.AddMinutes(1));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotActive", result.Error!.Code);
        Assert.True(notification.IsDismissed);
    }

    private static DomainResult<Notification> CreateNotification() =>
        Notification.Create(
            household_id,
            NotificationType.LowStock,
            NotificationSeverity.Warning,
            "Stock bajo",
            "Quedan pocas unidades.",
            "Item",
            entity_id,
            "low-stock:item:2026-11-12");
}
