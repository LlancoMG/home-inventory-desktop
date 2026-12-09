using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Reconoce preguntas por vencimientos («¿qué está por vencer?», «¿qué vence
/// esta semana?», «vencidos») sin llamar al modelo y extrae el horizonte en
/// días si la frase lo indica. «¿Cuándo vence la leche?» no entra: es una
/// consulta de stock de un artículo puntual.
/// </summary>
public static partial class AssistantExpiryPlanner
{
    public const int maximum_days = 90;

    private static readonly string[] triggers =
    [
        "por vencer",
        "por caducar",
        "proximo a vencer",
        "proximos a vencer",
        "proxima a vencer",
        "proximas a vencer",
        "a punto de vencer",
        "que vence",
        "que se vence",
        "que vencen",
        "que se vencen",
        "que va a vencer",
        "que se va a vencer",
        "que van a vencer",
        "que se van a vencer",
        "vencimientos",
        "vencimiento proximo",
        "caducan",
        "caduca pronto"
    ];

    private static readonly string[] expired_triggers =
    [
        "vencido",
        "vencida",
        "se vencio",
        "se vencieron"
    ];

    public static bool IsExpiryRequest(string? text) => TryParse(text, out _);

    /// <summary>
    /// Devuelve verdadero si el texto pide vencimientos. <paramref name="days"/>
    /// queda nulo cuando la frase no fija un horizonte; entonces se usa el aviso
    /// de vencimiento configurado en el hogar.
    /// </summary>
    public static bool TryParse(string? text, out int? days)
    {
        days = null;
        var normalized = Normalize(text);
        if (normalized.Length < 4 || normalized.Contains("cuando vence", StringComparison.Ordinal))
        {
            return false;
        }

        var asks_expired = expired_triggers.Any(trigger =>
            normalized.Contains(trigger, StringComparison.Ordinal));
        var asks_upcoming = triggers.Any(trigger =>
            normalized.Contains(trigger, StringComparison.Ordinal));
        if (!asks_expired && !asks_upcoming)
        {
            return false;
        }

        days = ParseDays(normalized) ?? (asks_upcoming ? null : 0);
        return true;
    }

    /// <summary>Horizonte para un argumento de <c>/vencimientos</c> («7», «15 días», «mes»).</summary>
    public static int? ParseCommandDays(string? argument)
    {
        var normalized = Normalize(argument);
        if (normalized.Length == 0)
        {
            return null;
        }

        if (int.TryParse(normalized, NumberStyles.None, CultureInfo.InvariantCulture, out var plain))
        {
            return Math.Clamp(plain, 0, maximum_days);
        }

        return ParseDays(normalized);
    }

    private static int? ParseDays(string normalized)
    {
        var day_match = DaysPattern().Match(normalized);
        if (day_match.Success
            && int.TryParse(day_match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var day_count))
        {
            return Math.Clamp(day_count, 0, maximum_days);
        }

        var week_match = WeeksPattern().Match(normalized);
        if (week_match.Success
            && int.TryParse(week_match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var week_count))
        {
            return Math.Clamp(week_count * 7, 0, maximum_days);
        }

        var words = $" {normalized} ";
        if (words.Contains(" pasado manana ", StringComparison.Ordinal))
        {
            return 2;
        }

        if (words.Contains(" manana ", StringComparison.Ordinal))
        {
            return 1;
        }

        if (words.Contains(" hoy ", StringComparison.Ordinal))
        {
            return 0;
        }

        if (words.Contains(" quincena ", StringComparison.Ordinal))
        {
            return 15;
        }

        if (words.Contains(" mes ", StringComparison.Ordinal))
        {
            return 30;
        }

        if (words.Contains(" semana ", StringComparison.Ordinal))
        {
            return 7;
        }

        return null;
    }

    private static string Normalize(string? text)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var decomposed = trimmed.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var previous_was_space = false;
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                previous_was_space = false;
            }
            else if (!previous_was_space)
            {
                builder.Append(' ');
                previous_was_space = true;
            }
        }

        return builder.ToString().Trim();
    }

    [GeneratedRegex(@"\b(\d{1,3}) ?dias?\b", RegexOptions.CultureInvariant)]
    private static partial Regex DaysPattern();

    [GeneratedRegex(@"\b(\d{1,2}) ?semanas?\b", RegexOptions.CultureInvariant)]
    private static partial Regex WeeksPattern();
}
