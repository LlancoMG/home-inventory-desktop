using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Notifications;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Notifications;

public sealed class NotificationUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public NotificationUseCasesTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();

        _current_user = new CurrentUser(_user_id, _household_id);
        _clock = new TestClock(new DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    // --- CU-61: ListNotifications ---

    [Fact]
    public async Task ListNotifications_ReturnsVisibleInSeverityAndDateOrder()
    {
        var info = await AddNotificationAsync(
            NotificationType.LowStock,
            NotificationSeverity.Info,
            created_at: _clock.UtcNow.AddMinutes(3));
        var critical = await AddNotificationAsync(
            NotificationType.OutOfStock,
            NotificationSeverity.Critical,
            created_at: _clock.UtcNow);
        var warning = await AddNotificationAsync(
            NotificationType.LoanOverdue,
            NotificationSeverity.Warning,
            created_at: _clock.UtcNow.AddMinutes(1));
        var household = await AddNotificationAsync(
            NotificationType.Expired,
            NotificationSeverity.Warning,
            user_id: null,
            created_at: _clock.UtcNow.AddMinutes(2));

        var handler = new ListNotificationsHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new ListNotificationsQuery());

        Assert.True(result.IsSuccess);
        Assert.Equal(
            [critical.Id, household.Id, warning.Id, info.Id],
            result.Value!.Select(notification => notification.Id));
        Assert.All(result.Value!, notification => Assert.False(notification.IsRead));
    }

    [Fact]
    public async Task ListNotifications_ExcludesDismissedResolvedAndOtherUsersNotifications()
    {
        var visible = await AddNotificationAsync(NotificationType.LowStock);
        var dismissed = await AddNotificationAsync(NotificationType.Expired, NotificationSeverity.Critical);
        var resolved = await AddNotificationAsync(NotificationType.OutOfStock, NotificationSeverity.Critical);
        await AddNotificationAsync(
            NotificationType.WarrantyExpiring,
            NotificationSeverity.Info,
            user_id: Guid.NewGuid());

        dismissed.Dismiss(_clock.UtcNow);
        resolved.Resolve(_clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var handler = new ListNotificationsHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new ListNotificationsQuery());

        Assert.True(result.IsSuccess);
        var notification = Assert.Single(result.Value!);
        Assert.Equal(visible.Id, notification.Id);
    }

    [Fact]
    public async Task ListNotifications_OnlyUnread_FiltersReadNotifications()
    {
        var unread = await AddNotificationAsync(NotificationType.LowStock);
        var read = await AddNotificationAsync(NotificationType.LoanDueSoon, NotificationSeverity.Info);
        read.MarkAsRead(_clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var handler = new ListNotificationsHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new ListNotificationsQuery(OnlyUnread: true));

        Assert.True(result.IsSuccess);
        var notification = Assert.Single(result.Value!);
        Assert.Equal(unread.Id, notification.Id);
    }

    [Fact]
    public async Task ListNotifications_Since_FiltersOlderNotifications()
    {
        var older = await AddNotificationAsync(
            NotificationType.LowStock,
            created_at: _clock.UtcNow.AddHours(-2));
        var newer = await AddNotificationAsync(
            NotificationType.LoanOverdue,
            created_at: _clock.UtcNow.AddHours(-1));

        var handler = new ListNotificationsHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(
            new ListNotificationsQuery(Since: _clock.UtcNow.AddMinutes(-90)));

        Assert.True(result.IsSuccess);
        var notification = Assert.Single(result.Value!);
        Assert.Equal(newer.Id, notification.Id);
        Assert.NotEqual(older.Id, notification.Id);
    }

    [Fact]
    public async Task ListNotifications_HidesSnoozedAndShowsItAfterTheDate()
    {
        var notification = await AddNotificationAsync(NotificationType.LoanOverdue);
        notification.Snooze(_clock.UtcNow.AddDays(2), _clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var handler = new ListNotificationsHandler(_db_context, _current_user, _clock);
        var snoozed_result = await handler.HandleAsync(new ListNotificationsQuery());
        Assert.True(snoozed_result.IsSuccess);
        Assert.Empty(snoozed_result.Value!);

        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        var visible_result = await handler.HandleAsync(new ListNotificationsQuery());

        Assert.True(visible_result.IsSuccess);
        var visible = Assert.Single(visible_result.Value!);
        Assert.Equal(notification.Id, visible.Id);
    }

    [Fact]
    public async Task ListNotifications_WithoutAuthentication_Fails()
    {
        var handler = new ListNotificationsHandler(
            _db_context,
            new CurrentUser(Guid.Empty, _household_id),
            _clock);

        var result = await handler.HandleAsync(new ListNotificationsQuery());

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotAuthenticated", result.Error!.Code);
        Assert.Equal(ErrorType.Unauthorized, result.Error.Type);
    }

    // --- CU-62: MarkAsRead ---

    [Fact]
    public async Task MarkAsRead_SetsTheTimestampAndReturnsTheNotification()
    {
        var notification = await AddNotificationAsync(NotificationType.LowStock);
        var handler = new MarkNotificationAsReadHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new MarkNotificationAsReadCommand(notification.Id));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.IsRead);
        Assert.Equal(_clock.UtcNow, result.Value.ReadAtUtc);
        var stored = await _db_context.Notifications.AsNoTracking().SingleAsync();
        Assert.Equal(_clock.UtcNow, stored.ReadAtUtc);
    }

    [Fact]
    public async Task MarkAsRead_AlreadyRead_IsIdempotent()
    {
        var notification = await AddNotificationAsync(NotificationType.LowStock);
        notification.MarkAsRead(_clock.UtcNow.AddHours(-1));
        await _db_context.SaveChangesAsync();
        var handler = new MarkNotificationAsReadHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new MarkNotificationAsReadCommand(notification.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(_clock.UtcNow.AddHours(-1), result.Value!.ReadAtUtc);
    }

    [Fact]
    public async Task MarkAsRead_FromAnotherUser_ReturnsNotFound()
    {
        var notification = await AddNotificationAsync(
            NotificationType.LowStock,
            user_id: Guid.NewGuid());
        var handler = new MarkNotificationAsReadHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new MarkNotificationAsReadCommand(notification.Id));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotFound", result.Error!.Code);
        Assert.Equal(ErrorType.NotFound, result.Error.Type);
    }

    [Fact]
    public async Task MarkAsRead_DismissedNotification_ReturnsConflict()
    {
        var notification = await AddNotificationAsync(NotificationType.LowStock);
        notification.Dismiss(_clock.UtcNow);
        await _db_context.SaveChangesAsync();
        var handler = new MarkNotificationAsReadHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new MarkNotificationAsReadCommand(notification.Id));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotActive", result.Error!.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
    }

    [Fact]
    public async Task MarkAsRead_WithoutAuthentication_Fails()
    {
        var handler = new MarkNotificationAsReadHandler(
            _db_context,
            new CurrentUser(Guid.Empty, _household_id),
            _clock);

        var result = await handler.HandleAsync(new MarkNotificationAsReadCommand(Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotAuthenticated", result.Error!.Code);
    }

    [Fact]
    public async Task MarkAllAsRead_ReadsOnlyActiveUnreadNotifications()
    {
        var first = await AddNotificationAsync(NotificationType.LowStock);
        var second = await AddNotificationAsync(NotificationType.LoanOverdue);
        var already_read = await AddNotificationAsync(NotificationType.LoanDueSoon, NotificationSeverity.Info);
        var dismissed = await AddNotificationAsync(NotificationType.Expired, NotificationSeverity.Critical);
        var resolved = await AddNotificationAsync(NotificationType.OutOfStock, NotificationSeverity.Critical);
        var other_user = await AddNotificationAsync(
            NotificationType.ChangedByOther,
            NotificationSeverity.Info,
            user_id: Guid.NewGuid());

        already_read.MarkAsRead(_clock.UtcNow.AddHours(-2));
        dismissed.Dismiss(_clock.UtcNow);
        resolved.Resolve(_clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var handler = new MarkAllNotificationsAsReadHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value);
        var stored = await _db_context.Notifications.AsNoTracking()
            .ToDictionaryAsync(notification => notification.Id);
        Assert.Equal(_clock.UtcNow, stored[first.Id].ReadAtUtc);
        Assert.Equal(_clock.UtcNow, stored[second.Id].ReadAtUtc);
        Assert.Equal(_clock.UtcNow.AddHours(-2), stored[already_read.Id].ReadAtUtc);
        Assert.Null(stored[dismissed.Id].ReadAtUtc);
        Assert.Null(stored[resolved.Id].ReadAtUtc);
        Assert.Null(stored[other_user.Id].ReadAtUtc);
    }

    [Fact]
    public async Task MarkAllAsRead_WithoutNotifications_ReturnsZero()
    {
        var handler = new MarkAllNotificationsAsReadHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value);
    }

    [Fact]
    public async Task MarkAllAsRead_WithoutAuthentication_Fails()
    {
        var handler = new MarkAllNotificationsAsReadHandler(
            _db_context,
            new CurrentUser(Guid.Empty, _household_id),
            _clock);

        var result = await handler.HandleAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotAuthenticated", result.Error!.Code);
    }

    // --- CU-63: SnoozeNotification ---

    [Fact]
    public async Task Snooze_SetsTheDateAndHidesTheNotification()
    {
        var notification = await AddNotificationAsync(NotificationType.LoanOverdue);
        var until = _clock.UtcNow.AddDays(3);
        var handler = new SnoozeNotificationHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new SnoozeNotificationCommand(notification.Id, until));

        Assert.True(result.IsSuccess);
        Assert.Equal(until, result.Value!.SnoozedUntilUtc);
        var stored = await _db_context.Notifications.AsNoTracking().SingleAsync();
        Assert.Equal(until, stored.SnoozedUntilUtc);
    }

    [Fact]
    public async Task Snooze_DateInThePast_ReturnsValidationError()
    {
        var notification = await AddNotificationAsync(NotificationType.LoanOverdue);
        var handler = new SnoozeNotificationHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new SnoozeNotificationCommand(
            notification.Id,
            _clock.UtcNow.AddMinutes(-1)));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.InvalidSnooze", result.Error!.Code);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
    }

    [Fact]
    public async Task Snooze_DismissedNotification_ReturnsConflict()
    {
        var notification = await AddNotificationAsync(NotificationType.LoanOverdue);
        notification.Dismiss(_clock.UtcNow);
        await _db_context.SaveChangesAsync();
        var handler = new SnoozeNotificationHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new SnoozeNotificationCommand(
            notification.Id,
            _clock.UtcNow.AddDays(1)));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotActive", result.Error!.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
    }

    [Fact]
    public async Task Snooze_NotFound_ReturnsNotFound()
    {
        var handler = new SnoozeNotificationHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new SnoozeNotificationCommand(
            Guid.NewGuid(),
            _clock.UtcNow.AddDays(1)));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task Snooze_WithoutAuthentication_Fails()
    {
        var handler = new SnoozeNotificationHandler(
            _db_context,
            new CurrentUser(Guid.Empty, _household_id),
            _clock);

        var result = await handler.HandleAsync(new SnoozeNotificationCommand(
            Guid.NewGuid(),
            _clock.UtcNow.AddDays(1)));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotAuthenticated", result.Error!.Code);
    }

    // --- CU-64: DismissNotification ---

    [Fact]
    public async Task Dismiss_SetsTheTimestampAndHidesTheNotification()
    {
        var notification = await AddNotificationAsync(NotificationType.LowStock);
        var handler = new DismissNotificationHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new DismissNotificationCommand(notification.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(_clock.UtcNow, result.Value!.DismissedAtUtc);
        var list_handler = new ListNotificationsHandler(_db_context, _current_user, _clock);
        var list = await list_handler.HandleAsync(new ListNotificationsQuery());
        Assert.True(list.IsSuccess);
        Assert.Empty(list.Value!);
    }

    [Fact]
    public async Task Dismiss_Twice_IsIdempotent()
    {
        var notification = await AddNotificationAsync(NotificationType.LowStock);
        var handler = new DismissNotificationHandler(_db_context, _current_user, _clock);
        await handler.HandleAsync(new DismissNotificationCommand(notification.Id));

        var result = await handler.HandleAsync(new DismissNotificationCommand(notification.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(_clock.UtcNow, result.Value!.DismissedAtUtc);
    }

    [Fact]
    public async Task Dismiss_FromAnotherUser_ReturnsNotFound()
    {
        var notification = await AddNotificationAsync(
            NotificationType.LowStock,
            user_id: Guid.NewGuid());
        var handler = new DismissNotificationHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new DismissNotificationCommand(notification.Id));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task Dismiss_WithoutAuthentication_Fails()
    {
        var handler = new DismissNotificationHandler(
            _db_context,
            new CurrentUser(Guid.Empty, _household_id),
            _clock);

        var result = await handler.HandleAsync(new DismissNotificationCommand(Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Notification.NotAuthenticated", result.Error!.Code);
    }

    [Fact]
    public void NotificationDto_ExposesTheReadStateAndValueEquality()
    {
        var dto = new NotificationDto(
            Guid.NewGuid(),
            null,
            NotificationType.LowStock,
            NotificationSeverity.Warning,
            "Título",
            "Mensaje",
            "Item",
            Guid.NewGuid(),
            "low-stock:item:2026-11-12",
            _clock.UtcNow.AddHours(-1),
            _clock.UtcNow,
            null,
            null,
            null,
            1);

        Assert.True(dto.IsRead);
        Assert.Equal(dto, dto with { });
        Assert.NotEqual(dto, dto with { Title = "Otro" });
        Assert.False((dto with { ReadAtUtc = null }).IsRead);
        Assert.Contains("Título", dto.ToString());
    }

    private async Task<Notification> AddNotificationAsync(
        NotificationType type = NotificationType.LowStock,
        NotificationSeverity? severity = null,
        Guid? user_id = null,
        DateTimeOffset? created_at = null,
        Guid? entity_id = null)
    {
        var notification = Notification.Create(
            _household_id,
            type,
            severity ?? Notification.DefaultSeverityFor(type),
            $"Aviso {type}",
            $"Mensaje {type}",
            "Item",
            entity_id ?? Guid.NewGuid(),
            $"{type}:{Guid.NewGuid():N}:2026-11-12",
            user_id).Value!;

        if (created_at is DateTimeOffset created_at_value)
        {
            _db_context.Entry(notification).Property(item => item.CreatedAtUtc).CurrentValue =
                created_at_value;
        }

        await _db_context.Notifications.AddAsync(notification);
        await _db_context.SaveChangesAsync();
        return notification;
    }

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; set; }
    }
}
