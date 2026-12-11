using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Notifications;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Resumen que el bot envía apenas aparecen avisos nuevos en el centro de
/// notificaciones. Junta todos los avisos nuevos en un solo mensaje corto,
/// agrupados por tipo, para no mandar un mensaje por cada uno.
/// </summary>
public static class AssistantNotificationDigest
{
    /// <summary>Máximo de avisos detallados para que el mensaje entre en uno solo.</summary>
    public const int maximum_items = 20;

    /// <summary>Recorte del mensaje de cada aviso para no inflar el mensaje.</summary>
    public const int maximum_detail_length = 110;

    private static readonly (NotificationType Type, string Icon, string Title)[] sections =
    [
        (NotificationType.Expired, AssistantText.icon_cancelled, "Vencidos"),
        (NotificationType.OutOfStock, "🚫", "Sin stock"),
        (NotificationType.LoanOverdue, "⏰", "Préstamos vencidos"),
        (NotificationType.LowStock, AssistantText.icon_low_stock, "Stock bajo"),
        (NotificationType.ExpiryApproaching, "⏰", "Por vencer"),
        (NotificationType.LoanDueSoon, "📅", "Devoluciones próximas"),
        (NotificationType.WarrantyExpiring, "🛡️", "Garantías por vencer"),
        (NotificationType.ChangedByOther, "🔄", "Cambios de otros usuarios")
    ];

    /// <summary>
    /// Arma el mensaje con los avisos recibidos. Devuelve nulo si no hay nada
    /// que contar, para no mandar mensajes vacíos.
    /// </summary>
    /// <param name="message_title">Título del mensaje: «Avisos nuevos» al instante, «Avisos pendientes» en los envíos con horario.</param>
    public static string? BuildMessage(IReadOnlyList<NotificationDto> notifications, string message_title = "Avisos nuevos")
    {
        ArgumentNullException.ThrowIfNull(notifications);
        if (notifications.Count == 0)
        {
            return null;
        }

        var lines = new List<string>
        {
            AssistantText.Title("🔔", message_title)
        };
        var pending = maximum_items;
        var included = 0;
        foreach (var (type, icon, title) in sections)
        {
            if (pending == 0)
            {
                break;
            }

            var matching = notifications
                .Where(notification => notification.Type == type)
                .OrderByDescending(notification => notification.CreatedAtUtc)
                .ThenBy(notification => notification.Title, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            if (matching.Length == 0)
            {
                continue;
            }

            lines.Add(string.Empty);
            lines.Add($"{icon} {AssistantText.Bold($"{title} ({matching.Length})")}");
            foreach (var notification in matching.Take(pending))
            {
                lines.Add(
                    $"• {AssistantText.Bold(ItemName(notification.Title))} — " +
                    AssistantText.Path(Shorten(notification.Message)));
                included++;
                pending--;
            }
        }

        var omitted = notifications.Count - included;
        if (omitted > 0)
        {
            lines.Add(string.Empty);
            lines.Add(AssistantText.Hint(
                $"…y {AssistantText.Count(omitted, "aviso más", "avisos más")} en la app."));
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Hint(
            "Abrí la app para marcarlos como leídos, posponerlos o descartarlos."));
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

    private static string Shorten(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        return trimmed.Length <= maximum_detail_length
            ? trimmed
            : trimmed[..(maximum_detail_length - 1)].TrimEnd() + "…";
    }
}
