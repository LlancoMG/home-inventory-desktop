namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Gira puntos del plano alrededor de un centro. Se usa para que los espacios
/// contenidos acompañen la rotación de su padre conservando su posición
/// relativa y su orientación.
/// </summary>
public static class PlanRotationCalculator
{
    public static (decimal X, decimal Z) RotatePoint(
        decimal x,
        decimal z,
        decimal center_x,
        decimal center_z,
        decimal degrees)
    {
        if (degrees == 0)
        {
            return (x, z);
        }

        var radians = (double)degrees * Math.PI / 180d;
        var cosine = (decimal)Math.Cos(radians);
        var sine = (decimal)Math.Sin(radians);
        var delta_x = x - center_x;
        var delta_z = z - center_z;

        return (
            Math.Round(center_x + (delta_x * cosine) - (delta_z * sine), 2, MidpointRounding.AwayFromZero),
            Math.Round(center_z + (delta_x * sine) + (delta_z * cosine), 2, MidpointRounding.AwayFromZero));
    }

    /// <summary>Lleva un ángulo al rango [0, 360).</summary>
    public static decimal NormalizeAngle(decimal degrees)
    {
        var normalized = degrees % 360m;
        return normalized < 0 ? normalized + 360m : normalized;
    }

    /// <summary>
    /// Devuelve el giro más corto entre dos ángulos, en (-180, 180].
    /// </summary>
    public static decimal ShortestDelta(decimal from_degrees, decimal to_degrees)
    {
        var delta = NormalizeAngle(to_degrees - from_degrees);
        return delta > 180m ? delta - 360m : delta;
    }
}
