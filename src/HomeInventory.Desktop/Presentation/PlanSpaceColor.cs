using System.Globalization;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Normaliza el color de un espacio y elige un color de texto legible sobre él.
/// Un color vacío o mal formado no debe romper el plano: se usa el color
/// sugerido para el tipo de espacio.
/// </summary>
public static class PlanSpaceColor
{
    public const string light_text = "#FFFFFF";
    public const string dark_text = "#1B2330";

    public static string Normalize(string? color, SpaceType type)
    {
        if (TryParse(color, out var red, out var green, out var blue))
        {
            return $"#{red:X2}{green:X2}{blue:X2}";
        }

        return SpaceOptionsBuilder.SuggestColor(type);
    }

    public static string ForegroundFor(string? color)
    {
        if (!TryParse(color, out var red, out var green, out var blue))
        {
            return light_text;
        }

        // Luminancia perceptual: los colores claros necesitan texto oscuro.
        var luminance = ((0.299 * red) + (0.587 * green) + (0.114 * blue)) / 255d;
        return luminance > 0.6 ? dark_text : light_text;
    }

    public static bool TryParse(string? color, out byte red, out byte green, out byte blue)
    {
        red = 0;
        green = 0;
        blue = 0;

        if (string.IsNullOrWhiteSpace(color))
        {
            return false;
        }

        var text = color.Trim();
        if (text.Length < 2 || text[0] != '#')
        {
            return false;
        }

        var hex = text[1..];
        if (hex.Length == 3)
        {
            hex = string.Concat(hex.Select(character => new string(character, 2)));
        }

        if (hex.Length != 6)
        {
            return false;
        }

        return byte.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out red)
            && byte.TryParse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out green)
            && byte.TryParse(hex[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out blue);
    }
}
