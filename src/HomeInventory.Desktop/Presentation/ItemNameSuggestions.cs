using System.Globalization;
using System.Text;
using HomeInventory.Application.Items;

namespace HomeInventory.Desktop.Presentation;

/// <summary>Resultado de buscar artículos existentes mientras se escribe un nombre.</summary>
public sealed record ItemNameMatches(IReadOnlyList<ItemListRowDto> Similar, ItemListRowDto? Exact);

/// <summary>
/// Sugerencias del editor de artículos (T-12.11): los que empiezan igual van
/// primero y después los que contienen el texto. Sin distinguir mayúsculas ni
/// tildes, para que «azucar» encuentre «Azúcar».
/// </summary>
public static class ItemNameSuggestions
{
    public const int maximum_suggestions = 6;
    public const int minimum_text_length = 2;

    public static ItemNameMatches Find(IReadOnlyList<ItemListRowDto> known_items, string? text)
    {
        var wanted = Normalize(text ?? string.Empty);
        if (wanted.Length < minimum_text_length)
        {
            return new ItemNameMatches([], null);
        }

        var scored = known_items
            .Select(item => (Item: item, Name: Normalize(item.Name)))
            .Where(candidate => candidate.Name.Contains(wanted, StringComparison.Ordinal))
            .OrderBy(candidate => candidate.Name.StartsWith(wanted, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(candidate => candidate.Item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var exact = scored.FirstOrDefault(candidate => candidate.Name == wanted).Item;
        return new ItemNameMatches(
            scored.Take(maximum_suggestions).Select(candidate => candidate.Item).ToList(),
            exact);
    }

    /// <summary>Minúsculas, sin tildes y sin espacios de más.</summary>
    public static string Normalize(string text)
    {
        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        return string.Join(' ', builder.ToString().Normalize(NormalizationForm.FormC).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
