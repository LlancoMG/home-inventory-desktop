using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Comprueba si un punto de las coordenadas locales de un espacio cae dentro
/// de su figura. Lo usan la herramienta de puertas y el corte 3D para tratar
/// igual los rectángulos, los óvalos y los polígonos, incluidos los cóncavos.
/// </summary>
public static class SpaceShapeGeometry
{
    public static bool IsInside(
        SpaceShapeKind shape_kind,
        string? shape_points,
        double width,
        double depth,
        double x,
        double z)
    {
        if (width <= 0 || depth <= 0)
        {
            return false;
        }

        if (x < 0 || x > width || z < 0 || z > depth)
        {
            return false;
        }

        if (shape_kind == SpaceShapeKind.Ellipse)
        {
            var radius_x = width / 2;
            var radius_z = depth / 2;
            var normalized_x = (x - radius_x) / radius_x;
            var normalized_z = (z - radius_z) / radius_z;
            return (normalized_x * normalized_x) + (normalized_z * normalized_z) <= 1;
        }

        if (shape_kind == SpaceShapeKind.Polygon)
        {
            var points = SpaceShape.Parse(shape_points);
            if (points.Count >= SpaceShape.minimum_points)
            {
                return IsInsidePolygon(
                    points
                        .Select(point => (
                            X: (double)point.X * width,
                            Z: (double)point.Y * depth))
                        .ToList(),
                    x,
                    z);
            }
        }

        return true;
    }

    private static bool IsInsidePolygon(
        IReadOnlyList<(double X, double Z)> points,
        double x,
        double z)
    {
        var inside = false;
        for (int current = 0, previous = points.Count - 1;
             current < points.Count;
             previous = current++)
        {
            var current_point = points[current];
            var previous_point = points[previous];
            if ((current_point.Z > z) != (previous_point.Z > z)
                && x < ((previous_point.X - current_point.X)
                    * (z - current_point.Z)
                    / (previous_point.Z - current_point.Z))
                    + current_point.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
