using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Datos de un préstamo reconocidos en la frase. Los que faltan se piden
/// después con botones.
/// </summary>
public sealed record AssistantLoanRequest(
    string ItemQuery,
    string? ContactName = null,
    decimal? Quantity = null,
    DateOnly? ReturnDate = null);

/// <summary>Devolución pedida en el chat: artículo y, si se nombra, contacto.</summary>
public sealed record AssistantLoanReturnRequest(
    string ItemQuery,
    string? ContactName = null);

/// <summary>
/// Reconoce pedidos de préstamo escritos en lenguaje natural, por ejemplo
/// «prestale el taladro a Juan por una semana» o «le presté 2 sillas a Marta
/// hasta el 20/12». Solo acepta frases que empiezan con el verbo prestar para
/// no confundir consultas con una escritura.
/// </summary>
public static partial class AssistantLoanPlanner
{
    private const int maximum_item_length = 200;
    private const int maximum_contact_length = 100;

    private static readonly HashSet<string> loan_verbs = new(StringComparer.Ordinal)
    {
        "presta",
        "prestale",
        "prestales",
        "prestar",
        "prestarle",
        "preste",
        "prestele",
        "prestaselo",
        "prestasela",
        "prestamo"
    };

    private static readonly HashSet<string> leading_words = new(StringComparer.Ordinal)
    {
        "favor",
        "gustaria",
        "hoy",
        "le",
        "les",
        "me",
        "necesito",
        "podes",
        "podrias",
        "por",
        "puedes",
        "quiero",
        "registra",
        "registrar",
        "anota",
        "anotar",
        "un",
        "ya"
    };

    private static readonly HashSet<string> leading_articles = new(StringComparer.Ordinal)
    {
        "el",
        "la",
        "los",
        "las",
        "que"
    };

    private static readonly Dictionary<string, int> number_words = new(StringComparer.Ordinal)
    {
        ["un"] = 1,
        ["una"] = 1,
        ["uno"] = 1,
        ["dos"] = 2,
        ["tres"] = 3,
        ["cuatro"] = 4,
        ["cinco"] = 5,
        ["seis"] = 6,
        ["siete"] = 7,
        ["ocho"] = 8,
        ["nueve"] = 9,
        ["diez"] = 10
    };

    private static readonly string[] contact_separators = [" al ", " a ", " para "];

    private static readonly HashSet<string> return_verbs = new(StringComparer.Ordinal)
    {
        "devolvio",
        "devolvieron",
        "devolvi",
        "devolvimos",
        "devuelve",
        "devuelven",
        "devolver",
        "devolve",
        "devuelto",
        "devuelta",
        "devueltos",
        "devueltas"
    };

    private static readonly HashSet<string> question_words = new(StringComparer.Ordinal)
    {
        "cuando",
        "como",
        "donde",
        "quien",
        "quienes",
        "cual",
        "cuales",
        "cuanto",
        "cuantos",
        "por",
        "porque"
    };

    private static readonly HashSet<string> return_filler_words = new(StringComparer.Ordinal)
    {
        "anota",
        "anotar",
        "como",
        "favor",
        "hoy",
        "le",
        "les",
        "lo",
        "la",
        "marca",
        "marcar",
        "me",
        "nos",
        "por",
        "quiero",
        "registra",
        "registrar",
        "se",
        "ya",
        "que"
    };

    private static readonly HashSet<string> object_articles = new(StringComparer.Ordinal)
    {
        "el",
        "la",
        "los",
        "las",
        "un",
        "una",
        "unos",
        "unas",
        "mi",
        "mis"
    };

    private static readonly HashSet<string> loan_list_words = new(StringComparer.Ordinal)
    {
        "prestado",
        "prestada",
        "prestados",
        "prestadas",
        "prestamos"
    };

    public static bool IsLoanRequest(string? text) =>
        TryParse(text, DateOnly.MinValue, out _);

    public static bool IsReturnRequest(string? text) =>
        TryParseReturn(text, out _);

    /// <summary>
    /// Reconoce «Juan me devolvió el taladro», «me devolvieron la escalera» o
    /// «marcá como devuelto el taladro». Lo que va antes del verbo, o entre el
    /// verbo y el artículo («me devolvió Juan el taladro»), es el contacto.
    /// </summary>
    public static bool TryParseReturn(string? text, out AssistantLoanReturnRequest? request)
    {
        request = null;
        var trimmed = (text ?? string.Empty).Trim().TrimEnd('.', '!', '?', ';');
        if (trimmed.Length == 0 || trimmed.StartsWith('/'))
        {
            return false;
        }

        var words = trimmed.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (question_words.Contains(NormalizeWord(words[0])) || trimmed.StartsWith('¿'))
        {
            return false;
        }

        var verb_index = Array.FindIndex(
            words,
            0,
            Math.Min(words.Length, 5),
            word => return_verbs.Contains(NormalizeWord(word)));
        if (verb_index < 0)
        {
            return false;
        }

        var contact_words = words
            .Take(verb_index)
            .Where(word => !return_filler_words.Contains(NormalizeWord(word)))
            .ToList();
        var body = words.Skip(verb_index + 1).ToList();
        while (body.Count > 0 && NormalizeWord(body[0]) is "de" or "del" or "que")
        {
            body.RemoveAt(0);
        }

        var article_index = body.FindIndex(word => object_articles.Contains(NormalizeWord(word)));
        if (article_index > 0 && contact_words.Count == 0)
        {
            contact_words = body.Take(article_index).ToList();
            body = body.Skip(article_index).ToList();
        }

        var (item_query, _) = CleanItem(string.Join(' ', body));
        if (NormalizeWord(item_query.Split(' ')[0]) is "todo" or "todos" or "todas")
        {
            // «Ana me devolvió todo»: vale cualquier préstamo de ese contacto.
            item_query = string.Empty;
        }

        request = new AssistantLoanReturnRequest(
            item_query,
            CleanContact(string.Join(' ', contact_words)));
        return true;
    }

    /// <summary>
    /// Reconoce consultas de préstamos: «¿qué tengo prestado?», «mis
    /// préstamos», «¿qué le presté a Juan?».
    /// </summary>
    public static bool IsLoanListRequest(string? text)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith('/')
            || IsLoanRequest(trimmed) || IsReturnRequest(trimmed))
        {
            return false;
        }

        var words = NormalizeSentence(trimmed)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(NormalizeWord)
            .Where(word => word.Length > 0)
            .ToArray();
        if (words.Any(loan_list_words.Contains))
        {
            return true;
        }

        // «¿Cuándo me devuelve Juan el taladro?» se responde con la lista.
        if (words.Length > 0 && question_words.Contains(words[0]) && words.Any(return_verbs.Contains))
        {
            return true;
        }

        return words.Contains("preste")
            && words.Length > 0
            && (question_words.Contains(words[0]) || words[0] is "que" or "a" or "mis");
    }

    /// <summary>Contacto de «¿qué le presté a Juan?»; null si no se nombra.</summary>
    public static string? ParseLoanListContact(string? text)
    {
        var match = LoanListContactPattern().Match(NormalizeSentence(text ?? string.Empty));
        if (!match.Success)
        {
            return null;
        }

        return CleanContact(match.Groups["contact"].Value.Trim('?', '!', '.', ' '));
    }

    /// <summary>
    /// Interpreta la frase. <paramref name="today"/> sirve para convertir
    /// «por una semana» o «hasta el 20/12» en una fecha de devolución.
    /// </summary>
    public static bool TryParse(
        string? text,
        DateOnly today,
        out AssistantLoanRequest? request)
    {
        request = null;
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith('/'))
        {
            return false;
        }

        var words = trimmed.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var index = 0;
        while (index < words.Length && leading_words.Contains(NormalizeWord(words[index])))
        {
            index++;
        }

        if (index >= words.Length || !loan_verbs.Contains(NormalizeWord(words[index])))
        {
            return false;
        }

        var body = string.Join(' ', words.Skip(index + 1))
            .Trim()
            .TrimEnd('.', '!', '?', ';');
        request = ParseBody(body, today);
        return true;
    }

    /// <summary>
    /// Interpreta el texto que sigue a /prestar. Sin verbo, todo el texto es
    /// el artículo y, si lo hay, el contacto después de «a».
    /// </summary>
    public static AssistantLoanRequest ParseArgument(string? argument, DateOnly today) =>
        ParseBody((argument ?? string.Empty).Trim().TrimEnd('.', '!', '?', ';'), today);

    /// <summary>
    /// Fecha de devolución escrita por el usuario: «20/12», «20/12/2027»,
    /// «una semana», «10 días», «2 meses». Devuelve null si no se entiende.
    /// </summary>
    public static DateOnly? ParseReturnDate(string? text, DateOnly today)
    {
        var value = NormalizeSentence(text ?? string.Empty);
        if (value.Length == 0)
        {
            return null;
        }

        var date_match = DatePattern().Match(value);
        if (date_match.Success)
        {
            return BuildDate(date_match, today);
        }

        var duration_match = DurationPattern().Match(value);
        return duration_match.Success ? AddDuration(duration_match, today) : null;
    }

    private static AssistantLoanRequest ParseBody(string body, DateOnly today)
    {
        var (without_date, return_date) = ExtractReturnDate(body, today);
        var text = without_date.Trim();

        string item_part;
        string? contact_part = null;

        // «le presté a Juan el taladro»: el contacto va antes del artículo.
        var leading_contact = LeadingContactPattern().Match(text);
        if (leading_contact.Success)
        {
            contact_part = leading_contact.Groups["contact"].Value;
            item_part = leading_contact.Groups["item"].Value;
        }
        else
        {
            var separator_index = -1;
            var separator_length = 0;
            foreach (var separator in contact_separators)
            {
                var found = text.LastIndexOf(separator, StringComparison.OrdinalIgnoreCase);
                if (found > separator_index && found + separator.Length < text.Length)
                {
                    separator_index = found;
                    separator_length = separator.Length;
                }
            }

            item_part = separator_index < 0 ? text : text[..separator_index];
            contact_part = separator_index < 0 ? null : text[(separator_index + separator_length)..];
        }

        var (item_query, quantity) = CleanItem(item_part);
        return new AssistantLoanRequest(
            item_query,
            CleanContact(contact_part),
            quantity,
            return_date);
    }

    private static (string Text, DateOnly? ReturnDate) ExtractReturnDate(string body, DateOnly today)
    {
        var until = UntilPattern().Match(body);
        if (until.Success)
        {
            var date = ParseReturnDate(until.Groups["value"].Value, today);
            return (body[..until.Index], date);
        }

        var during = DuringPattern().Match(body);
        if (during.Success)
        {
            var date = ParseReturnDate(during.Groups["value"].Value, today);
            return (body[..during.Index], date);
        }

        return (body, null);
    }

    private static (string ItemQuery, decimal? Quantity) CleanItem(string value)
    {
        var words = value
            .Trim()
            .Trim('.', ',', ';', ':', '!', '?')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        decimal? quantity = null;

        while (words.Count > 0)
        {
            var normalized = NormalizeWord(words[0]);
            if (leading_articles.Contains(normalized))
            {
                words.RemoveAt(0);
                continue;
            }

            if (quantity is null && words.Count > 1 && TryParseQuantityWord(words[0], out var parsed))
            {
                quantity = parsed;
                words.RemoveAt(0);
                continue;
            }

            break;
        }

        var text = string.Join(' ', words).Trim();
        return (text.Length > maximum_item_length ? text[..maximum_item_length].TrimEnd() : text, quantity);
    }

    private static string? CleanContact(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var words = value
            .Trim()
            .Trim('.', ',', ';', ':', '!', '?')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        while (words.Count > 1 && NormalizeWord(words[0]) is "el" or "la" or "mi" or "los" or "las")
        {
            words.RemoveAt(0);
        }

        var contact = string.Join(' ', words).Trim();
        if (contact.Length == 0)
        {
            return null;
        }

        return contact.Length > maximum_contact_length
            ? contact[..maximum_contact_length].TrimEnd()
            : contact;
    }

    /// <summary>Cantidad escrita como número («2», «1,5») o palabra («dos»).</summary>
    public static bool TryParseQuantityWord(string value, out decimal quantity)
    {
        var text = value.Trim().Replace(',', '.');
        if (decimal.TryParse(
                text,
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out quantity)
            && quantity > 0)
        {
            return true;
        }

        if (number_words.TryGetValue(NormalizeWord(value), out var number))
        {
            quantity = number;
            return true;
        }

        quantity = 0;
        return false;
    }

    private static DateOnly? BuildDate(Match match, DateOnly today)
    {
        var day = int.Parse(match.Groups["day"].Value, CultureInfo.InvariantCulture);
        var month = int.Parse(match.Groups["month"].Value, CultureInfo.InvariantCulture);
        var year = today.Year;
        var explicit_year = match.Groups["year"].Success;
        if (explicit_year)
        {
            year = int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture);
            if (year < 100)
            {
                year += 2000;
            }
        }

        if (month is < 1 or > 12 || day < 1 || year is < 2000 or > 2100
            || day > DateTime.DaysInMonth(year, month))
        {
            return null;
        }

        var date = new DateOnly(year, month, day);
        if (!explicit_year && date < today && day <= DateTime.DaysInMonth(year + 1, month))
        {
            // «20/01» escrito en diciembre se refiere al año siguiente.
            date = new DateOnly(year + 1, month, day);
        }

        return date;
    }

    private static DateOnly? AddDuration(Match match, DateOnly today)
    {
        var amount_text = match.Groups["amount"].Value;
        var amount = 1;
        if (amount_text.Length > 0
            && !int.TryParse(amount_text, NumberStyles.None, CultureInfo.InvariantCulture, out amount)
            && !number_words.TryGetValue(amount_text, out amount))
        {
            return null;
        }

        if (amount is < 1 or > 365)
        {
            return null;
        }

        var unit = match.Groups["unit"].Value;
        return unit.StartsWith("dia", StringComparison.Ordinal) ? today.AddDays(amount)
            : unit.StartsWith("semana", StringComparison.Ordinal) ? today.AddDays(amount * 7)
            : today.AddMonths(amount);
    }

    private static string NormalizeSentence(string value)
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

        return builder.ToString().Trim();
    }

    internal static string NormalizeWord(string value)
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

    [GeneratedRegex(@"(?<day>\d{1,2})[/\-.](?<month>\d{1,2})(?:[/\-.](?<year>\d{2,4}))?")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"(?:^|\s)(?<amount>\d{1,3}|un|una|uno|dos|tres|cuatro|cinco|seis|siete|ocho|nueve|diez)?\s*(?<unit>dias?|semanas?|mes|meses)\b")]
    private static partial Regex DurationPattern();

    [GeneratedRegex(@"\s+hasta\s+(?:el\s+)?(?<value>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex UntilPattern();

    [GeneratedRegex(@"\s+(?:por|durante)\s+(?<value>(?:\d{1,3}|un|una|uno|dos|tres|cuatro|cinco|seis|siete|ocho|nueve|diez)?\s*(?:d[ií]as?|semanas?|mes|meses))\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DuringPattern();

    [GeneratedRegex(@"^(?:a|al)\s+(?<contact>\S+)\s+(?<item>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingContactPattern();

    [GeneratedRegex(@"(?:preste|prestado|prestada|prestados|prestadas|prestamos)\s+(?:a|al|de)\s+(?<contact>[^?!.]+)")]
    private static partial Regex LoanListContactPattern();
}
