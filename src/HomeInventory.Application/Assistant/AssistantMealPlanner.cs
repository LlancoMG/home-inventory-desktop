using System.Globalization;
using System.Text;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Detecta pedidos de ideas de comidas sin llamar al modelo. La lista de
/// disparadores es deliberadamente corta: una consulta de stock como
/// «¿cuánta comida queda?» no debe confundirse con una sugerencia.
/// </summary>
public static class AssistantMealPlanner
{
    private static readonly string[] triggers =
    [
        "que puedo cocinar",
        "que puedo comer",
        "que puedo preparar",
        "que cocino",
        "que comemos",
        "que hago de comer",
        "que hago para comer",
        "que hay para comer",
        "que preparo",
        "ideas de comida",
        "ideas de comidas",
        "ideas para comer",
        "menu con lo que hay",
        "receta con lo que",
        "recetas con lo que",
        "comidas con lo que",
        "cocinar con lo que",
        "recomendame comidas",
        "recomendame una comida",
        "sugerime",
        "sugiereme",
        "sugerencia",
        "sugerencias",
        "receta",
        "recetas",
        "algo para cocinar",
        "que puedo hacer de comer",
        "que puedo hacer para comer"
    ];

    private static readonly string[] expiring_triggers =
    [
        "venc",
        "caduc",
        "aprovech"
    ];

    public static bool IsMealRequest(string? text)
    {
        var normalized = Normalize(text);
        if (normalized.Length < 4)
        {
            return false;
        }

        return triggers.Any(trigger =>
            normalized.Contains(trigger, StringComparison.Ordinal));
    }

    /// <summary>
    /// Verdadero si el pedido de comidas pide priorizar lo que vence pronto:
    /// «recetas con lo que se vence», «priorizando vencimientos», «para aprovechar».
    /// </summary>
    public static bool PrioritizesExpiring(string? text)
    {
        var normalized = Normalize(text);
        return normalized.Length > 0
            && expiring_triggers.Any(trigger => normalized.Contains(trigger, StringComparison.Ordinal));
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
}
