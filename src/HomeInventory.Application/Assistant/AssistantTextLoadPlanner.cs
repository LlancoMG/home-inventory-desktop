using System.Globalization;
using System.Text;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

public sealed record AssistantTextLoadRequest(
    string Name,
    string? DestinationQuery)
{
    /// <summary>Cantidad indicada en la frase («2 leches», «1,5 kg de harina»), si la hay.</summary>
    public decimal? Quantity { get; init; }

    public UnitOfMeasure? Unit { get; init; }

    public bool HasQuantity => Quantity is not null;
}

/// <summary>
/// Reconoce pedidos de alta escritos en lenguaje natural. Solo acepta frases
/// que empiezan con un verbo de carga para no confundir consultas como
/// «¿dónde está la leche?» con una escritura.
/// </summary>
public static class AssistantTextLoadPlanner
{
    private static readonly HashSet<string> load_verbs = new(StringComparer.Ordinal)
    {
        "agrega",
        "agregar",
        "anade",
        "anadir",
        "carga",
        "cargar",
        "guarda",
        "guardar",
        "pon",
        "pone",
        "poner",
        "suma",
        "sumar"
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

    private static readonly HashSet<string> articles = new(StringComparer.Ordinal)
    {
        "el",
        "la",
        "las",
        "los",
        "un",
        "una",
        "unos",
        "unas"
    };

    private static readonly string[] destination_separators =
    [
        " en ",
        " dentro de ",
        " al ",
        " a la ",
        " a el ",
        ", en ",
        ", esta en ",
        " esta en "
    ];

    public static bool IsLoadRequest(string? text) => TryParse(text, out _);

    public static bool TryParse(
        string? text,
        out AssistantTextLoadRequest? request)
    {
        request = null;
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith('/'))
        {
            return false;
        }

        var original_words = trimmed.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var normalized_words = trimmed
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NormalizeWord)
            .ToArray();

        var index = 0;
        while (index < normalized_words.Length
            && leading_words.Contains(normalized_words[index]))
        {
            index++;
        }

        if (index >= normalized_words.Length
            || !load_verbs.Contains(normalized_words[index]))
        {
            return false;
        }

        var body = string.Join(' ', original_words.Skip(index + 1));
        return TryParseBody(body, out request);
    }

    public static bool TryParseCommandArgument(
        string? argument,
        out AssistantTextLoadRequest? request) =>
        TryParseBody(argument, out request);

    /// <summary>
    /// Separa un pedido con varios artículos: «guardá leche, 2 arroces y
    /// fideos en la alacena» devuelve tres pedidos con el mismo destino. Con
    /// un solo artículo devuelve una lista de uno.
    /// </summary>
    public static IReadOnlyList<AssistantTextLoadRequest> ParseItems(string? text)
    {
        if (!TryParse(text, out var single) || single is null)
        {
            return [];
        }

        var trimmed = (text ?? string.Empty).Trim();
        var original_words = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var index = 0;
        while (index < original_words.Length && leading_words.Contains(NormalizeWord(original_words[index])))
        {
            index++;
        }

        return SplitItems(string.Join(' ', original_words.Skip(index + 1)), single);
    }

    public static IReadOnlyList<AssistantTextLoadRequest> ParseCommandItems(string? argument) =>
        TryParseBody(argument, out var single) && single is not null
            ? SplitItems(argument, single)
            : [];

    private static IReadOnlyList<AssistantTextLoadRequest> SplitItems(
        string? body,
        AssistantTextLoadRequest single)
    {
        var trimmed = (body ?? string.Empty).Trim().Trim('.', ',', ';', ':', '!', '?');
        var separator = FindSeparator(trimmed);
        var name_part = separator < 0 ? trimmed : trimmed[..separator];
        var pieces = System.Text.RegularExpressions.Regex.Split(
            name_part,
            @"\s*[,;]\s*|\s+(?:y|e)\s+",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(100));
        if (pieces.Length < 2)
        {
            return [single];
        }

        var requests = new List<AssistantTextLoadRequest>(pieces.Length);
        foreach (var piece in pieces)
        {
            var words = piece.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var cleaned = words.Length > 0 && NormalizeWord(words[0]) is "articulo" or "producto"
                ? string.Join(' ', words.Skip(1))
                : piece;
            var (quantity, unit, name) = ExtractQuantity(CleanName(cleaned));
            if (name.Length > 0)
            {
                requests.Add(new AssistantTextLoadRequest(name, single.DestinationQuery)
                {
                    Quantity = quantity,
                    Unit = unit
                });
            }
        }

        return requests.Count >= 2 ? requests : [single];
    }

    private static bool TryParseBody(
        string? body,
        out AssistantTextLoadRequest? request)
    {
        request = null;
        var trimmed = (body ?? string.Empty).Trim().Trim('.', ',', ';', ':', '!', '?');
        if (trimmed.Length == 0)
        {
            return false;
        }

        var normalized_words = trimmed
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (normalized_words.Length > 0
            && NormalizeWord(normalized_words[0]) is "articulo" or "producto")
        {
            trimmed = string.Join(' ', normalized_words.Skip(1));
        }

        var separator = FindSeparator(trimmed);
        var name_part = separator < 0 ? trimmed : trimmed[..separator];
        var destination_part = separator < 0 ? null : trimmed[separator..];

        var name = CleanName(name_part);
        var (quantity, unit, name_without_quantity) = ExtractQuantity(name);
        name = name_without_quantity;
        if (name.Length == 0)
        {
            return false;
        }

        var destination = CleanDestination(destination_part);
        if (destination is null
            && NormalizeWord(name) is "foto" or "fotos" or "imagen" or "imagenes")
        {
            // «Cargar foto» es un pedido de la función de fotos, no un alta.
            return false;
        }

        request = new AssistantTextLoadRequest(name, destination)
        {
            Quantity = quantity,
            Unit = unit
        };
        return true;
    }

    private const decimal maximum_quantity = 9999m;

    private static readonly Dictionary<string, decimal> number_words = new(StringComparer.Ordinal)
    {
        ["dos"] = 2m,
        ["tres"] = 3m,
        ["cuatro"] = 4m,
        ["cinco"] = 5m,
        ["seis"] = 6m,
        ["siete"] = 7m,
        ["ocho"] = 8m,
        ["nueve"] = 9m,
        ["diez"] = 10m,
        ["once"] = 11m,
        ["doce"] = 12m,
        ["quince"] = 15m,
        ["veinte"] = 20m,
        ["docena"] = 12m
    };

    private static readonly Dictionary<string, UnitOfMeasure> unit_words = new(StringComparer.Ordinal)
    {
        ["unidad"] = UnitOfMeasure.Unit,
        ["unidades"] = UnitOfMeasure.Unit,
        ["u"] = UnitOfMeasure.Unit,
        ["kg"] = UnitOfMeasure.Kilogram,
        ["kilo"] = UnitOfMeasure.Kilogram,
        ["kilos"] = UnitOfMeasure.Kilogram,
        ["kilogramo"] = UnitOfMeasure.Kilogram,
        ["kilogramos"] = UnitOfMeasure.Kilogram,
        ["g"] = UnitOfMeasure.Gram,
        ["gr"] = UnitOfMeasure.Gram,
        ["grs"] = UnitOfMeasure.Gram,
        ["gramo"] = UnitOfMeasure.Gram,
        ["gramos"] = UnitOfMeasure.Gram,
        ["l"] = UnitOfMeasure.Liter,
        ["lt"] = UnitOfMeasure.Liter,
        ["lts"] = UnitOfMeasure.Liter,
        ["litro"] = UnitOfMeasure.Liter,
        ["litros"] = UnitOfMeasure.Liter,
        ["ml"] = UnitOfMeasure.Milliliter,
        ["mililitro"] = UnitOfMeasure.Milliliter,
        ["mililitros"] = UnitOfMeasure.Milliliter,
        ["paquete"] = UnitOfMeasure.Package,
        ["paquetes"] = UnitOfMeasure.Package,
        ["pack"] = UnitOfMeasure.Package,
        ["packs"] = UnitOfMeasure.Package
    };

    /// <summary>
    /// Separa una cantidad inicial del nombre: «2 leches» → 2 unidades de
    /// «leche»; «1,5 kg de harina» → 1,5 kg de «harina»; «media docena de
    /// huevos» → 6 unidades de «huevo». Si no hay cantidad, el nombre no cambia.
    /// </summary>
    private static (decimal? Quantity, UnitOfMeasure? Unit, string Name) ExtractQuantity(string name)
    {
        var words = name
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (words.Count < 2)
        {
            return (null, null, name);
        }

        var consumed = 0;
        decimal quantity;
        var first = NormalizeWord(words[0]);
        if (first == "media" && words.Count > 2 && NormalizeWord(words[1]) == "docena")
        {
            quantity = 6m;
            consumed = 2;
        }
        else if (TryParseNumber(words[0], out quantity))
        {
            consumed = 1;
            if (first != "docena" && consumed < words.Count && NormalizeWord(words[consumed]) == "docena")
            {
                quantity *= 12m;
                consumed++;
            }
        }
        else
        {
            return (null, null, name);
        }

        if (quantity <= 0m || quantity > maximum_quantity || consumed >= words.Count)
        {
            return (null, null, name);
        }

        UnitOfMeasure? explicit_unit = null;
        if (unit_words.TryGetValue(NormalizeWord(words[consumed]), out var unit)
            && consumed + 1 < words.Count)
        {
            explicit_unit = unit;
            consumed++;
        }

        if (consumed < words.Count && NormalizeWord(words[consumed]) == "de")
        {
            consumed++;
        }

        var rest = words.Skip(consumed).ToList();
        while (rest.Count > 0 && articles.Contains(NormalizeWord(rest[0])))
        {
            rest.RemoveAt(0);
        }

        if (rest.Count == 0)
        {
            return (null, null, name);
        }

        // Con unidad de medida el nombre queda como se escribió («papas»); sin
        // ella, «2 leches» habla de unidades y el artículo se nombra en singular.
        if (explicit_unit is null && quantity != 1m)
        {
            rest[0] = Singularize(rest[0]);
        }

        return (quantity, explicit_unit ?? UnitOfMeasure.Unit, string.Join(' ', rest));
    }

    private static bool TryParseNumber(string word, out decimal quantity)
    {
        var normalized = word.Trim().Replace(',', '.');
        if (decimal.TryParse(
            normalized,
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out quantity))
        {
            return true;
        }

        return number_words.TryGetValue(NormalizeWord(word), out quantity);
    }

    /// <summary>
    /// Singular aproximado del español para la primera palabra del nombre.
    /// Cubre los casos comunes de la despensa (leches, huevos, limones, panes,
    /// nueces) y deja igual lo que no reconoce.
    /// </summary>
    internal static string Singularize(string word)
    {
        if (word.Length < 4 || !word.EndsWith('s'))
        {
            return word;
        }

        var lower = word.ToLowerInvariant();
        if (lower.EndsWith("ones", StringComparison.Ordinal))
        {
            // limones → limón, jamones → jamón.
            return word[..^4] + (char.IsUpper(word[^4]) ? "ÓN" : "ón");
        }

        if (lower.EndsWith("ces", StringComparison.Ordinal))
        {
            // nueces → nuez.
            return word[..^3] + (char.IsUpper(word[^3]) ? "Z" : "z");
        }

        if (lower.EndsWith("es", StringComparison.Ordinal) && lower.Length > 4)
        {
            var before = lower[^3];
            if (before is 'l' or 'r' or 'n' or 'd' or 'j' or 'y')
            {
                // panes → pan, flores → flor, papeles → papel.
                return word[..^2];
            }
        }

        var previous = lower[^2];
        return previous is 'a' or 'e' or 'i' or 'o' or 'u' or 'á' or 'é' or 'ó'
            ? word[..^1]
            : word;
    }

    private static int FindSeparator(string body)
    {
        var earliest = -1;
        foreach (var separator in destination_separators)
        {
            var index = body.IndexOf(separator, StringComparison.OrdinalIgnoreCase);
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

    private static string CleanName(string value)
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

        var name = string.Join(' ', words).Trim();
        return name.Length > 200 ? name[..200].TrimEnd() : name;
    }

    private static string? CleanDestination(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim().TrimStart(',', ' ');
        foreach (var separator in destination_separators)
        {
            var token = separator.Trim();
            if (token.Length == 0)
            {
                continue;
            }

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

        while (words.Count > 0)
        {
            var word = NormalizeWord(words[0]);
            if (!articles.Contains(word)
                && word is not ("mi" or "mis" or "nuestro" or "nuestra"))
            {
                break;
            }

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
