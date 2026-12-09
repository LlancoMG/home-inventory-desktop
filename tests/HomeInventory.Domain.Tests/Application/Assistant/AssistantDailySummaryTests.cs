using HomeInventory.Application.Assistant;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Notifications;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantDailySummaryTests
{
    [Theory]
    [InlineData("2026-12-09 08:59", null, false)]
    [InlineData("2026-12-09 09:00", null, true)]
    [InlineData("2026-12-09 18:30", "2026-12-08", true)]
    [InlineData("2026-12-09 18:30", "2026-12-09", false)]
    public void IsDue_SendsOncePerDayAfterNine(string local_now, string? last_sent, bool expected)
    {
        var now = DateTime.Parse(local_now, System.Globalization.CultureInfo.InvariantCulture);
        DateOnly? last = last_sent is null
            ? null
            : DateOnly.Parse(last_sent, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expected, AssistantDailySummary.IsDue(now, last));
    }

    [Fact]
    public void BuildMessage_NoNotifications_ReturnsNull()
    {
        Assert.Null(AssistantDailySummary.BuildMessage([]));
    }

    [Fact]
    public void BuildMessage_GroupsByTypeAndEscapesNames()
    {
        var text = AssistantDailySummary.BuildMessage([
            Create(NotificationType.LowStock, "Stock bajo: Arroz", "Quedan 1 kg (mínimo 2 kg) · Casa > Cocina"),
            Create(NotificationType.ExpiryApproaching, "Vence pronto: Leche <entera>", "Vence el 10/12/2026 · Casa > Heladera"),
            Create(NotificationType.Expired, "Producto vencido: Yogur", "Venció el 08/12/2026 · Casa > Heladera"),
            Create(NotificationType.OutOfStock, "Sin stock: Café", "No quedan existencias (mínimo 1 unidad) · Casa")
        ]);

        Assert.NotNull(text);
        Assert.Contains("Resumen del día", text);
        Assert.Contains("Vencidos (1)", text);
        Assert.Contains("Por vencer (1)", text);
        Assert.Contains("Sin stock (1)", text);
        Assert.Contains("Stock bajo (1)", text);
        Assert.Contains("<b>Leche &lt;entera&gt;</b>", text);
        Assert.Contains("Casa › Heladera", text);
        Assert.True(text!.IndexOf("Vencidos", StringComparison.Ordinal) < text.IndexOf("Stock bajo", StringComparison.Ordinal));
    }

    [Fact]
    public void BuildMessage_ManyAlerts_CountsTheRest()
    {
        var notifications = Enumerable.Range(1, AssistantDailySummary.maximum_lines_per_section + 2)
            .Select(index => Create(NotificationType.LowStock, $"Stock bajo: Artículo {index}", "Quedan 0"))
            .ToArray();

        var text = AssistantDailySummary.BuildMessage(notifications);

        Assert.Contains("…y 2 avisos más", text);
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
