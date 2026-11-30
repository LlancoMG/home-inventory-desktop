using HomeInventory.Application.Notifications;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class NotificationsViewModelTests
{
    [Fact]
    public async Task InitializeAsync_EmptyDatabase_ShowsTheEmptyMessage()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new NotificationsViewModel(context.Service, context.Clock);

        await view_model.InitializeAsync();

        Assert.Empty(view_model.Notifications);
        Assert.True(view_model.IsEmpty);
        Assert.Equal(0, view_model.UnreadCount);
        Assert.False(view_model.HasUnread);
        Assert.Equal("0 avisos", view_model.CountLabel);
        Assert.Equal("Todo leído", view_model.UnreadLabel);
        Assert.Equal("No hay notificaciones pendientes.", view_model.StatusMessage);
        Assert.False(view_model.HasError);
    }

    [Fact]
    public async Task InitializeAsync_LoadsNotificationsInSeverityOrderAndCountsUnread()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var read_id = await context.CreateNotificationAsync(
            "Garantía por vencer",
            "La garantía vence pronto.",
            NotificationType.WarrantyExpiring,
            NotificationSeverity.Info);
        await context.CreateNotificationAsync(
            "Leche vencida",
            "La leche venció.",
            NotificationType.Expired,
            NotificationSeverity.Critical);
        await context.CreateNotificationAsync(
            "Stock bajo de arroz",
            "Queda poco arroz.",
            NotificationType.LowStock,
            NotificationSeverity.Warning);
        var read_result = await context.Service.MarkNotificationAsReadAsync(read_id);
        Assert.True(read_result.IsSuccess);

        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        Assert.Equal(3, view_model.Notifications.Count);
        Assert.False(view_model.IsEmpty);
        Assert.Equal("Leche vencida", view_model.Notifications[0].Title);
        Assert.Equal("Stock bajo de arroz", view_model.Notifications[1].Title);
        Assert.Equal("Garantía por vencer", view_model.Notifications[2].Title);
        Assert.Equal(2, view_model.UnreadCount);
        Assert.True(view_model.HasUnread);
        Assert.Equal("3 avisos", view_model.CountLabel);
        Assert.Equal("2 sin leer", view_model.UnreadLabel);
        Assert.Contains("2 sin leer", view_model.StatusMessage);
        Assert.Same(view_model.Notifications[0], view_model.SelectedNotification);
    }

    [Fact]
    public async Task NotificationRow_ExposesSeverityTypeAndStatusLabels()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync(
            "Leche vencida",
            "La leche venció.",
            NotificationType.Expired,
            NotificationSeverity.Critical);

        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        var row = Assert.Single(view_model.Notifications);
        Assert.Equal("Crítica", row.SeverityLabel);
        Assert.Equal("Vencido", row.TypeLabel);
        Assert.Equal("Artículo", row.EntityLabel);
        Assert.Equal("Sin leer", row.StatusLabel);
        Assert.True(row.IsCritical);
        Assert.False(row.IsWarning);
        Assert.True(row.IsUnread);
        Assert.False(row.IsRead);
        Assert.NotEmpty(row.CreatedLabel);
        Assert.Equal("La leche venció.", row.Message);
    }

    [Theory]
    [InlineData("StockLot", "Lote de stock")]
    [InlineData("Item", "Artículo")]
    [InlineData("Loan", "Préstamo")]
    [InlineData("Space", "Space")]
    [InlineData("", "Registro")]
    public void NotificationRow_MapsTheEntityTypeToAClearLabel(
        string entity_type,
        string expected_label)
    {
        var row = new NotificationRowViewModel(new NotificationDto(
            Guid.NewGuid(),
            null,
            NotificationType.LowStock,
            NotificationSeverity.Warning,
            "Stock bajo",
            "Quedan 2 unidades.",
            entity_type,
            null,
            "key",
            DateTimeOffset.UtcNow,
            null,
            null,
            null,
            null,
            1));

        Assert.Equal(expected_label, row.EntityLabel);
    }

    [Fact]
    public async Task MarkReadCommand_MarksTheSelectedNotificationAndUpdatesTheCounter()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var notification_id = await context.CreateNotificationAsync("Stock bajo de arroz");

        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedNotification = view_model.Notifications.Single();

        Assert.True(view_model.MarkReadCommand.CanExecute(null));
        await view_model.MarkReadCommand.ExecuteAsync();

        Assert.True(view_model.HasChanges);
        Assert.False(view_model.HasError);
        Assert.Equal(0, view_model.UnreadCount);
        Assert.True(view_model.Notifications.Single().IsRead);
        Assert.Contains("Notificación leída", view_model.StatusMessage);

        var stored = await context.Service.GetNotificationsAsync();
        Assert.True(stored.IsSuccess);
        Assert.True(Assert.Single(stored.Value!).IsRead);
        Assert.Equal(notification_id, stored.Value![0].Id);
    }

    [Fact]
    public async Task MarkReadAsync_WithoutAnUnreadSelection_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        await view_model.MarkReadAsync();

        Assert.Equal("Selecciona una notificación sin leer.", view_model.ErrorMessage);
        Assert.False(view_model.HasChanges);
    }

    [Fact]
    public async Task MarkAllReadCommand_MarksEveryVisibleNotification()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync("Aviso uno");
        await context.CreateNotificationAsync("Aviso dos");

        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        Assert.True(view_model.MarkAllReadCommand.CanExecute(null));
        await view_model.MarkAllReadCommand.ExecuteAsync();

        Assert.True(view_model.HasChanges);
        Assert.Equal(0, view_model.UnreadCount);
        Assert.All(view_model.Notifications, notification => Assert.True(notification.IsRead));
        Assert.Equal("2 notificaciones marcadas como leídas.", view_model.StatusMessage);

        var unread = await context.Service.GetNotificationsAsync(only_unread: true);
        Assert.True(unread.IsSuccess);
        Assert.Empty(unread.Value!);
    }

    [Fact]
    public async Task MarkAllReadAsync_WithoutUnreadNotifications_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        await view_model.MarkAllReadAsync();

        Assert.Equal("No hay notificaciones sin leer.", view_model.ErrorMessage);
    }

    [Fact]
    public async Task SnoozeCommand_HidesTheNotificationUntilTheSelectedDate()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var notification_id = await context.CreateNotificationAsync("Devolución próxima");

        var view_model = new NotificationsViewModel(context.Service);
        await view_model.InitializeAsync();
        view_model.SelectedNotification = view_model.Notifications.Single();
        view_model.SelectedSnoozeOption = view_model.SnoozeOptions.Single(option => option.Days == 3);

        await view_model.SnoozeCommand.ExecuteAsync();

        Assert.True(view_model.HasChanges);
        Assert.Empty(view_model.Notifications);
        Assert.True(view_model.IsEmpty);
        Assert.Contains("pospuesta hasta el", view_model.StatusMessage);

        var stored = await context.Service.GetNotificationsAsync();
        Assert.True(stored.IsSuccess);
        Assert.Empty(stored.Value!);

        await using var db_context = context.Database.CreateContext();
        var notification = await db_context.Notifications
            .SingleAsync(item => item.Id == notification_id);
        Assert.NotNull(notification.SnoozedUntilUtc);
        Assert.True(notification.SnoozedUntilUtc > DateTimeOffset.UtcNow.AddDays(2));
    }

    [Fact]
    public async Task SnoozeAsync_WithoutSelection_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        await view_model.SnoozeAsync();

        Assert.Equal("Selecciona una notificación para posponerla.", view_model.ErrorMessage);
    }

    [Fact]
    public async Task DismissCommand_RemovesTheNotificationFromTheList()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync("Aviso descartable");

        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedNotification = view_model.Notifications.Single();

        await view_model.DismissCommand.ExecuteAsync();

        Assert.True(view_model.HasChanges);
        Assert.Empty(view_model.Notifications);
        Assert.Contains("Notificación descartada", view_model.StatusMessage);

        var stored = await context.Service.GetNotificationsAsync();
        Assert.True(stored.IsSuccess);
        Assert.Empty(stored.Value!);
    }

    [Fact]
    public async Task DismissAsync_WithoutSelection_ShowsAnError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        await view_model.DismissAsync();

        Assert.Equal("Selecciona una notificación para descartarla.", view_model.ErrorMessage);
    }

    [Fact]
    public async Task RefreshAsync_KeepsTheSelectionWhenTheNotificationStillExists()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync("Aviso uno");
        await context.CreateNotificationAsync("Aviso dos");

        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();
        view_model.SelectedNotification = view_model.Notifications
            .Single(notification => notification.Title == "Aviso dos");

        await view_model.RefreshAsync();

        Assert.Equal("Aviso dos", view_model.SelectedNotification?.Title);
    }

    [Fact]
    public async Task NotificationsOfOtherUsers_AreNotListed()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync("Propio");
        await context.CreateNotificationAsync("Ajeno", user_id: Guid.NewGuid());

        var view_model = new NotificationsViewModel(context.Service, context.Clock);
        await view_model.InitializeAsync();

        var row = Assert.Single(view_model.Notifications);
        Assert.Equal("Propio", row.Title);
    }

    [Theory]
    [InlineData(NotificationType.ExpiryApproaching, "Vence pronto")]
    [InlineData(NotificationType.Expired, "Vencido")]
    [InlineData(NotificationType.LowStock, "Stock bajo")]
    [InlineData(NotificationType.OutOfStock, "Sin stock")]
    [InlineData(NotificationType.WarrantyExpiring, "Garantía")]
    [InlineData(NotificationType.LoanOverdue, "Préstamo vencido")]
    [InlineData(NotificationType.LoanDueSoon, "Devolución próxima")]
    [InlineData(NotificationType.ChangedByOther, "Cambio de otro usuario")]
    public void NotificationRow_MapsEveryTypeLabel(
        NotificationType type,
        string expected_label)
    {
        var row = new NotificationRowViewModel(CreateDto(type, NotificationSeverity.Info));

        Assert.Equal(expected_label, row.TypeLabel);
        Assert.Equal("Información", row.SeverityLabel);
        Assert.False(row.IsCritical);
        Assert.False(row.IsWarning);
    }

    [Fact]
    public void NotificationRow_MapsAReadWarning()
    {
        var row = new NotificationRowViewModel(CreateDto(
            NotificationType.LowStock,
            NotificationSeverity.Warning,
            read_at_utc: DateTimeOffset.UtcNow));

        Assert.Equal("Advertencia", row.SeverityLabel);
        Assert.True(row.IsWarning);
        Assert.True(row.IsRead);
        Assert.False(row.IsUnread);
        Assert.Equal("Leída", row.StatusLabel);
    }

    private static NotificationDto CreateDto(
        NotificationType type,
        NotificationSeverity severity,
        DateTimeOffset? read_at_utc = null) =>
        new(
            Guid.NewGuid(),
            null,
            type,
            severity,
            "Título",
            "Mensaje",
            "Item",
            null,
            "clave",
            DateTimeOffset.UtcNow,
            read_at_utc,
            null,
            null,
            null,
            1);
}
