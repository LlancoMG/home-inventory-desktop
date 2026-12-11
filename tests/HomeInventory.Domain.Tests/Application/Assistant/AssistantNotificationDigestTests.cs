using HomeInventory.Application.Assistant;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Notifications;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantNotificationDigestTests
{
    [Fact]
    public void BuildMessage_NoNotifications_ReturnsNull()
    {
        Assert.Null(AssistantNotificationDigest.BuildMessage([]));
    }

    [Fact]
    public void BuildMessage_GroupsAllTypesAndEscapesNames()
    {
        var text = AssistantNotificationDigest.BuildMessage([
            Create(NotificationType.LowStock, "Stock bajo: Arroz", "Quedan 1 kg (mínimo 2 kg) · Casa > Cocina"),
            Create(NotificationType.ExpiryApproaching, "Vence pronto: Leche <entera>", "Vence el 10/12/2026 · Casa > Heladera"),
            Create(NotificationType.Expired, "Producto vencido: Yogur", "Venció el 08/12/2026 · Casa > Heladera"),
            Create(NotificationType.OutOfStock, "Sin stock: Café", "No quedan existencias · Casa"),
            Create(NotificationType.WarrantyExpiring, "Garantía por vencer: Taladro", "Vence el 20/12/2026"),
            Create(NotificationType.LoanOverdue, "Préstamo vencido: Juan — Silla", "Venció el 01/12/2026"),
            Create(NotificationType.LoanDueSoon, "Devolución próxima: Marta — Mesa", "Vence mañana"),
            Create(NotificationType.ChangedByOther, "Cambio de otro usuario: Harina", "Lo movió Ana")
        ]);

        Assert.NotNull(text);
        Assert.Contains("Avisos nuevos", text);
        Assert.Contains("Vencidos (1)", text);
        Assert.Contains("Sin stock (1)", text);
        Assert.Contains("Préstamos vencidos (1)", text);
        Assert.Contains("Stock bajo (1)", text);
        Assert.Contains("Por vencer (1)", text);
        Assert.Contains("Devoluciones próximas (1)", text);
        Assert.Contains("Garantías por vencer (1)", text);
        Assert.Contains("Cambios de otros usuarios (1)", text);
        Assert.Contains("<b>Leche &lt;entera&gt;</b>", text);
        Assert.Contains("Casa › Heladera", text);
        Assert.True(
            text!.IndexOf("Vencidos", StringComparison.Ordinal) <
            text.IndexOf("Stock bajo", StringComparison.Ordinal));
    }

    [Fact]
    public void BuildMessage_ManyAlerts_CapsDetailsAndCountsTheRest()
    {
        var notifications = Enumerable.Range(1, AssistantNotificationDigest.maximum_items + 3)
            .Select(index => Create(NotificationType.LowStock, $"Stock bajo: Artículo {index}", "Quedan 0"))
            .ToArray();

        var text = AssistantNotificationDigest.BuildMessage(notifications);

        Assert.NotNull(text);
        Assert.Contains("Stock bajo (23)", text);
        Assert.Contains("…y 3 avisos más en la app.", text);
    }

    [Fact]
    public void BuildMessage_LongDetails_AreTruncated()
    {
        var long_message = new string('x', AssistantNotificationDigest.maximum_detail_length + 20);
        var text = AssistantNotificationDigest.BuildMessage([
            Create(NotificationType.LowStock, "Stock bajo: Arroz", long_message)
        ]);

        Assert.NotNull(text);
        Assert.Contains("…", text);
        Assert.DoesNotContain(long_message, text);
    }

    private static NotificationDto Create(NotificationType type, string title, string message) =>
        new(
            Guid.NewGuid(),
            null,
            type,
            NotificationSeverity.Warning,
            title,
            message,
            "Item",
            null,
            $"test:{Guid.NewGuid():N}",
            DateTimeOffset.UtcNow,
            null,
            null,
            null,
            null,
            1);
}
