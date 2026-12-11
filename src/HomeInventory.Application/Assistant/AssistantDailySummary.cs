using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Notifications;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Resumen diario que el bot envía a los chats autorizados con los avisos
/// pendientes de vencimientos y de stock. Es solo informativo: los avisos se
/// gestionan desde el centro de notificaciones de la app.
/// </summary>
public static class AssistantDailySummary
{
    public const int maximum_lines_per_section = 15;

    /// <summary>Hora local a partir de la cual se envía el resumen del día.</summary>
    public static readonly TimeOnly send_time = new(9, 0);

    private static readonly (NotificationType Type, string Icon, string Title)[] sections =
    [
        (NotificationType.Expired, AssistantText.icon_cancelled, "Vencidos"),
        (NotificationType.ExpiryApproaching, "⏰", "Por vencer"),
        (NotificationType.OutOfStock, "🚫", "Sin stock"),
        (NotificationType.LowStock, AssistantText.icon_low_stock, "Stock bajo")
    ];

    public static IReadOnlyCollection<NotificationType> IncludedTypes { get; } =
        sections.Select(section => section.Type).ToArray();

    /// <summary>
    /// Verdadero si en <paramref name="local_now"/> ya pasó la hora de envío y
    /// todavía no se mandó el resumen de ese día. Si la app se abre después de
    /// la hora, el resumen sale en ese momento.
    /// </summary>
    public static bool IsDue(DateTime local_now, DateOnly? last_sent_date) =>
        IsDue(local_now, last_sent_date, send_time);

    /// <summary>Igual que <see cref="IsDue(DateTime, DateOnly?)"/> con la hora elegida en Ajustes (T-14.16).</summary>
    public static bool IsDue(DateTime local_now, DateOnly? last_sent_date, TimeOnly due_time)
    {
        var today = DateOnly.FromDateTime(local_now);
        return (last_sent_date is null || last_sent_date < today)
            && TimeOnly.FromDateTime(local_now) >= due_time;
    }

    /// <summary>
    /// Arma el mensaje con los avisos incluidos. Devuelve nulo si no hay nada
    /// que contar, para no mandar mensajes vacíos.
    /// </summary>
    public static string? BuildMessage(IReadOnlyList<NotificationDto> notifications)
    {
        ArgumentNullException.ThrowIfNull(notifications);

        var lines = new List<string>
        {
            AssistantText.Title("🔔", "Resumen del día")
        };
        var total = 0;
        foreach (var (type, icon, title) in sections)
        {
            var matching = notifications
                .Where(notification => notification.Type == type)
                .OrderBy(notification => notification.Title, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            if (matching.Length == 0)
            {
                continue;
            }

            total += matching.Length;
            lines.Add(string.Empty);
            lines.Add($"{icon} {AssistantText.Bold($"{title} ({matching.Length})")}");
            foreach (var notification in matching.Take(maximum_lines_per_section))
            {
                lines.Add(
                    $"• {AssistantText.Bold(ItemName(notification.Title))} — " +
                    AssistantText.Path(notification.Message));
            }

            if (matching.Length > maximum_lines_per_section)
            {
                lines.Add(AssistantText.Hint(
                    $"…y {AssistantText.Count(matching.Length - maximum_lines_per_section, "aviso más", "avisos más")}."));
            }
        }

        if (total == 0)
        {
            return null;
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Hint(
            "Pedime «¿qué está por vencer?» o «recetas con lo que vence» para más detalle."));
        return string.Join('\n', lines);
    }

    /// <summary>«Vence pronto: Leche» → «Leche».</summary>
    private static string ItemName(string title)
    {
        var separator = title.IndexOf(": ", StringComparison.Ordinal);
        return separator >= 0 && separator + 2 < title.Length
            ? title[(separator + 2)..]
            : title;
    }
}
