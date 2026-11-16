using System.Globalization;

namespace HomeInventory.Domain.Spaces;

/// <summary>Figura con la que se dibuja un espacio en el plano 2D.</summary>
public enum SpaceShapeKind
{
    Rectangle = 0,
    Ellipse = 1,
    Polygon = 2
}

/// <summary>
/// Contorno de un espacio. Los puntos de un polígono se guardan normalizados
/// entre 0 y 1 dentro del rectángulo del espacio, de modo que la figura
/// conserva su forma al cambiar el tamaño o el zoom del plano.
/// </summary>
public static class SpaceShape
{
    public const int minimum_points = 3;
    public const int maximum_points = 64;

    /// <summary>
    /// Valida y normaliza el contorno. Los rectángulos y óvalos no necesitan
    /// puntos; los polígonos se guardan como <c>x,y;x,y;...</c> con cuatro
    /// decimales y cultura invariante.
    /// </summary>
    public static bool TryNormalize(
        SpaceShapeKind kind,
        string? points,
        out string normalized,
        out string? error)
    {
        normalized = string.Empty;
        error = null;

        if (kind != SpaceShapeKind.Polygon)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(points))
        {
            error = "La figura poligonal necesita al menos tres puntos.";
            return false;
        }

        var parsed = new List<(decimal X, decimal Y)>();
        var tokens = points.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var token in tokens)
        {
            var coordinates = token.Split(',', StringSplitOptions.TrimEntries);
            if (coordinates.Length != 2
                || !decimal.TryParse(coordinates[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var x)
                || !decimal.TryParse(coordinates[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var y))
            {
                error = "Los puntos de la figura deben tener el formato x,y.";
                return false;
            }

            if (x < 0 || x > 1 || y < 0 || y > 1)
            {
                error = "Los puntos de la figura deben estar entre 0 y 1.";
                return false;
            }

            parsed.Add((x, y));
        }

        if (parsed.Count < minimum_points)
        {
            error = "La figura poligonal necesita al menos tres puntos.";
            return false;
        }

        if (parsed.Count > maximum_points)
        {
            error = $"La figura poligonal admite como máximo {maximum_points} puntos.";
            return false;
        }

        normalized = string.Join(
            ';',
            parsed.Select(point => string.Create(
                CultureInfo.InvariantCulture,
                $"{Math.Round(point.X, 4)},{Math.Round(point.Y, 4)}")));
        return true;
    }

    /// <summary>Devuelve los puntos de un contorno normalizado.</summary>
    public static IReadOnlyList<(decimal X, decimal Y)> Parse(string? points)
    {
        if (string.IsNullOrWhiteSpace(points))
        {
            return [];
        }

        var result = new List<(decimal X, decimal Y)>();
        foreach (var token in points.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var coordinates = token.Split(',', StringSplitOptions.TrimEntries);
            if (coordinates.Length == 2
                && decimal.TryParse(coordinates[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var x)
                && decimal.TryParse(coordinates[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var y))
            {
                result.Add((x, y));
            }
        }

        return result;
    }
}
