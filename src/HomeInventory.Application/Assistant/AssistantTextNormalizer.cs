using System.Globalization;
using System.Text;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Normalización común para comparar textos del chat: minúsculas, sin tildes y
/// solo letras, dígitos y espacios simples.
/// </summary>
internal static class AssistantTextNormalizer
{
    public static string ForComparison(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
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
}
