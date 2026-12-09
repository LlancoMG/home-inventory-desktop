using System.Globalization;
using System.Text;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Ruta determinista de las consultas. Detecta si el usuario pregunta por una
/// ubicación o por stock y quita palabras vacías antes de buscar en FTS5. No
/// llama a la base ni al modelo.
/// </summary>
public static class AssistantQueryPlanner
{
    private static readonly HashSet<string> stock_markers = new(StringComparer.Ordinal)
    {
        "cuanto",
        "cuanta",
        "cuantos",
        "cuantas",
        "queda",
        "quedan",
        "quedaba",
        "quedaban",
        "stock",
        "inventario",
        "tengo",
        "tenes",
        "tenemos",
        "hay"
    };

    private static readonly HashSet<string> stopwords = new(StringComparer.Ordinal)
    {
        "a",
        "al",
        "algo",
        "como",
        "con",
        "cual",
        "cuales",
        "de",
        "decime",
        "decis",
        "deje",
        "del",
        "donde",
        "el",
        "en",
        "encontra",
        "es",
        "esa",
        "ese",
        "eso",
        "esta",
        "estan",
        "este",
        "favor",
        "fue",
        "gracias",
        "guarde",
        "hola",
        "la",
        "las",
        "le",
        "les",
        "lo",
        "los",
        "me",
        "mi",
        "mis",
        "necesito",
        "nos",
        "para",
        "por",
        "porfa",
        "podes",
        "podrias",
        "puedes",
        "que",
        "quiero",
        "se",
        "sabe",
        "sabes",
        "sabrias",
        "sera",
        "sin",
        "son",
        "te",
        "tengo",
        "tenes",
        "tenemos",
        "un",
        "una",
        "unas",
        "unos",
        "ubicacion"
    };

    private static readonly char[] token_trim_characters =
    [
        '¿', '?', '¡', '!', '.', ',', ';', ':', '"', '\'', '(', ')',
        '[', ']', '{', '}', '«', '»', '“', '”', '‘', '’', '-', '_', '/', '\\'
    ];

    /// <summary>
    /// Devuelve <see cref="AssistantIntent.CheckStock"/> si la frase usa una
    /// palabra de cantidad; en caso contrario, una consulta de ubicación.
    /// </summary>
    public static AssistantIntent DetectIntent(string? text) =>
        Tokenize(text).Any(token => stock_markers.Contains(Normalize(token)))
            ? AssistantIntent.CheckStock
            : AssistantIntent.FindItem;

    /// <summary>
    /// Quita signos, artículos, preposiciones y palabras de pregunta. Conserva
    /// los términos útiles en su forma original para que FTS5 los busque.
    /// </summary>
    public static string ExtractQuery(string? text)
    {
        var terms = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in Tokenize(text))
        {
            var normalized = Normalize(token);
            if (normalized.Length < 2 ||
                stopwords.Contains(normalized) ||
                stock_markers.Contains(normalized))
            {
                continue;
            }

            if (seen.Add(token))
            {
                terms.Add(token);
            }
        }

        return string.Join(' ', terms);
    }

    private static IEnumerable<string> Tokenize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            yield break;
        }

        foreach (var raw in text.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries))
        {
            var token = raw.Trim(token_trim_characters);
            if (token.Length > 0)
            {
                yield return token;
            }
        }
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
