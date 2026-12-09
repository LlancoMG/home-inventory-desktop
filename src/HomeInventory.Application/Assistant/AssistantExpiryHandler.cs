using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Responde «¿qué está por vencer?» con los lotes vencidos y los que vencen
/// dentro del horizonte pedido. Solo lee el inventario: no llama al modelo ni
/// abre operaciones pendientes.
/// </summary>
public sealed class AssistantExpiryHandler
{
    public const int maximum_listed_lots = 25;

    private readonly IAssistantInventory _inventory;

    public AssistantExpiryHandler(IAssistantInventory inventory)
    {
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> AnswerAsync(
        int? days,
        CancellationToken cancellation_token = default)
    {
        var report_result = await _inventory.ListExpiringAsync(days, cancellation_token);
        if (report_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(report_result.Error!);
        }

        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(new AssistantReply(BuildReport(report_result.Value!))));
    }

    public static string BuildReport(AssistantExpiryReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var horizon = report.Days == 0
            ? "hoy"
            : $"los próximos {AssistantText.Count(report.Days, "día", "días")}";
        var expired = report.Lots
            .Where(lot => lot.ExpiryDate < report.Today)
            .OrderBy(lot => lot.ExpiryDate)
            .ToArray();
        var upcoming = report.Lots
            .Where(lot => lot.ExpiryDate >= report.Today)
            .OrderBy(lot => lot.ExpiryDate)
            .ToArray();

        if (expired.Length == 0 && upcoming.Length == 0)
        {
            return report.Days == 0
                ? $"{AssistantText.Done("No hay nada vencido ni que venza hoy")}"
                : $"{AssistantText.Done($"Nada vence en {horizon}")}\n" +
                  AssistantText.Hint("Tampoco hay artículos vencidos.");
        }

        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_expiry, report.Days == 0
                ? "Vencidos y lo que vence hoy"
                : $"Vencimientos de {horizon}")
        };

        var listed = 0;
        if (expired.Length > 0)
        {
            lines.Add(string.Empty);
            lines.Add($"{AssistantText.icon_cancelled} {AssistantText.Bold($"Ya vencidos ({expired.Length})")}");
            listed += AddLots(lines, expired, report.Today, maximum_listed_lots - listed);
        }

        if (upcoming.Length > 0 && listed < maximum_listed_lots)
        {
            lines.Add(string.Empty);
            lines.Add($"⏰ {AssistantText.Bold($"Por vencer ({upcoming.Length})")}");
            listed += AddLots(lines, upcoming, report.Today, maximum_listed_lots - listed);
        }

        var hidden = report.Lots.Count - listed;
        if (hidden > 0)
        {
            lines.Add(string.Empty);
            lines.Add(AssistantText.Hint(
                $"…y {AssistantText.Count(hidden, "lote más", "lotes más")}. El detalle completo está en la app de escritorio."));
        }

        if (upcoming.Length > 0)
        {
            lines.Add(string.Empty);
            lines.Add(AssistantText.Hint(
                $"{AssistantText.icon_meal} Pedime «recetas con lo que vence» para aprovecharlos."));
        }

        return string.Join('\n', lines);
    }

    /// <summary>«venció hace 3 días», «vence hoy», «vence mañana», «vence en 5 días».</summary>
    public static string DescribeExpiry(DateOnly expiry_date, DateOnly today)
    {
        var difference = expiry_date.DayNumber - today.DayNumber;
        return difference switch
        {
            < -1 => $"venció hace {-difference} días",
            -1 => "venció ayer",
            0 => "vence hoy",
            1 => "vence mañana",
            _ => $"vence en {difference} días"
        };
    }

    private static int AddLots(
        List<string> lines,
        IReadOnlyList<AssistantExpiringLot> lots,
        DateOnly today,
        int remaining)
    {
        var count = Math.Min(lots.Count, Math.Max(remaining, 0));
        for (var index = 0; index < count; index++)
        {
            var lot = lots[index];
            lines.Add(
                $"• {AssistantText.Bold(lot.ItemName)} · " +
                AssistantText.Escape(AssistantText.Quantity(lot.Quantity, lot.Unit)) +
                $" — {AssistantText.Escape(DescribeExpiry(lot.ExpiryDate, today))} ({AssistantText.Date(lot.ExpiryDate)})");
            if (!string.IsNullOrWhiteSpace(lot.LocationPath))
            {
                lines.Add($"    {AssistantText.icon_location} {AssistantText.Path(lot.LocationPath)}");
            }
        }

        return count;
    }
}
