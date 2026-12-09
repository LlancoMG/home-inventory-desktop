using System.Globalization;
using System.Text;

namespace HomeInventory.Application.Assistant;

public sealed record AssistantItemActionRequest(
    string ItemQuery,
    string? DestinationQuery);

/// <summary>
/// Reconoce pedidos de eliminación y movimiento escritos en lenguaje natural.
/// Solo acepta frases que empiezan con un verbo de acción para no confundir
/// consultas como «¿dónde está el taladro?» con una escritura.
/// </summary>
public static class AssistantItemActionPlanner
{
    private static readonly HashSet<string> delete_verbs = new(StringComparer.Ordinal)
    {
        "borra",
        "borrar",
        "descarta",
        "descartar",
        "elimina",
        "eliminar",
        "quita",
        "quitar",
        "saca",
        "sacar"
    };

    private static readonly HashSet<string> move_verbs = new(StringComparer.Ordinal)
    {
        "cambia",
        "cambiar",
        "move",
        "mueva",
        "mueve",
        "mover",
        "mueveme",
        "pasa",
        "pasar",
        "traslada",
        "trasladar"
    };

    private static readonly HashSet<string> leading_words = new(StringComparer.Ordinal)
    {
        "favor",
        "gustaria",
        "me",
        "necesito",
        "podes",
        "podrias",
        "por",
        "puedes",
        "quiero"
    };

    private static readonly string[] destination_separators =
    [
        " hacia ",
        " para ",
        " al ",
        " a la ",
        " a el ",
        " a "
    ];

    public static bool IsDeleteRequest(string? text) =>
        TryParseDelete(text, out _);

    public static bool IsMoveRequest(string? text) =>
        TryParseMove(text, out _);

    public static bool TryParseDelete(
        string? text,
        out string? item_query)
    {
        item_query = null;
        var body = ExtractBody(text, delete_verbs, out var found);
        if (!found)
        {
            return false;
        }

        var cleaned = CleanObject(body);
        if (cleaned.Length == 0)
        {
            return false;
        }

        item_query = cleaned;
        return true;
    }

    public static bool TryParseMove(
        string? text,
        out AssistantItemActionRequest? request)
    {
        request = null;
        var body = ExtractBody(text, move_verbs, out var found);
        if (!found)
        {
            return false;
        }

        var separator = FindDestinationSeparator(body);
        var item_part = separator < 0 ? body : body[..separator];
        var destination_part = separator < 0 ? null : body[separator..];
        var item_query = CleanObject(item_part);
        if (item_query.Length == 0)
        {
            return false;
        }

        request = new AssistantItemActionRequest(
            item_query,
            CleanDestination(destination_part));
        return true;
    }

    private static string ExtractBody(
        string? text,
        HashSet<string> verbs,
        out bool found)
    {
        found = false;
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith('/'))
        {
            return string.Empty;
        }

        var words = trimmed.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var index = 0;
        while (index < words.Length && leading_words.Contains(NormalizeWord(words[index])))
        {
            index++;
        }

        if (index >= words.Length || !verbs.Contains(NormalizeWord(words[index])))
        {
            return string.Empty;
        }

        found = true;
        return string.Join(' ', words.Skip(index + 1));
    }

    private static int FindDestinationSeparator(string body)
    {
        var earliest = -1;
        foreach (var separator in destination_separators)
        {
            var index = body.LastIndexOf(separator, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                continue;
            }

            var content_index = index + separator.Length;
            if (content_index >= body.Length)
            {
                continue;
            }

            if (earliest < 0 || index < earliest)
            {
                earliest = index;
            }
        }

        return earliest;
    }

    private static string CleanObject(string value)
    {
        var words = value
            .Trim()
            .Trim('.', ',', ';', ':', '!', '?')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        while (words.Count > 0
            && NormalizeWord(words[0]) is "que" or "un" or "una" or "unos" or "unas"
                or "el" or "la" or "los" or "las")
        {
            words.RemoveAt(0);
        }

        var text = string.Join(' ', words).Trim();
        return text.Length > 200 ? text[..200].TrimEnd() : text;
    }

    private static string? CleanDestination(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        foreach (var separator in destination_separators)
        {
            var token = separator.Trim();
            if (text.Equals(token, StringComparison.OrdinalIgnoreCase)
                || text.StartsWith(token + " ", StringComparison.OrdinalIgnoreCase))
            {
                text = text[token.Length..].TrimStart();
                break;
            }
        }

        var words = text
            .Trim()
            .Trim('.', ',', ';', ':', '!', '?')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        while (words.Count > 0
            && NormalizeWord(words[0]) is "el" or "la" or "los" or "las"
                or "un" or "una" or "mi" or "mis")
        {
            words.RemoveAt(0);
        }

        var destination = string.Join(' ', words).Trim();
        if (destination.Length == 0)
        {
            return null;
        }

        return destination.Length > 100 ? destination[..100].TrimEnd() : destination;
    }

    private static string NormalizeWord(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }
}
