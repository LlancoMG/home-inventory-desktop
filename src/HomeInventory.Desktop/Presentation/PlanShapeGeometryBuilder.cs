using System.Windows;
using System.Windows.Media;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Construye la figura que dibuja un espacio en el plano. Los puntos de un
/// polígono se interpretan normalizados (0 a 1) dentro del rectángulo del
/// espacio, de modo que la figura se adapta a cualquier tamaño.
/// </summary>
public static class PlanShapeGeometryBuilder
{
    public static Geometry Build(
        SpaceShapeKind shape_kind,
        string? shape_points,
        double width,
        double height)
    {
        if (width <= 0 || height <= 0)
        {
            return Geometry.Empty;
        }

        Geometry geometry = shape_kind switch
        {
            SpaceShapeKind.Ellipse => new EllipseGeometry(new Rect(0, 0, width, height)),
            SpaceShapeKind.Polygon when SpaceShape.Parse(shape_points) is { Count: >= 3 } points =>
                BuildPolygon(points, width, height),
            _ => new RectangleGeometry(new Rect(0, 0, width, height))
        };

        geometry.Freeze();
        return geometry;
    }

    private static Geometry BuildPolygon(
        IReadOnlyList<(decimal X, decimal Y)> points,
        double width,
        double height)
    {
        var figure = new PathFigure
        {
            IsClosed = true,
            IsFilled = true,
            StartPoint = new Point((double)points[0].X * width, (double)points[0].Y * height)
        };

        for (var index = 1; index < points.Count; index++)
        {
            figure.Segments.Add(new LineSegment(
                new Point((double)points[index].X * width, (double)points[index].Y * height),
                isStroked: true));
        }

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }
}
