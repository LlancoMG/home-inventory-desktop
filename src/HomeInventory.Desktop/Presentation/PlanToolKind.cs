using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Herramienta activa de la paleta del plano 2D.
/// </summary>
public enum PlanToolKind
{
    Select,
    Rectangle,
    Ellipse,
    Polygon,
    Door,
    Opening,
    Wall,
}

public static class PlanToolKindExtensions
{
    /// <summary>
    /// Figura que crea cada herramienta. Devuelve <c>false</c> para la
    /// selección y para las herramientas de puertas, aberturas y paredes, que
    /// no crean espacios.
    /// </summary>
    public static bool TryGetShapeKind(this PlanToolKind tool, out SpaceShapeKind shape_kind)
    {
        switch (tool)
        {
            case PlanToolKind.Rectangle:
                shape_kind = SpaceShapeKind.Rectangle;
                return true;
            case PlanToolKind.Ellipse:
                shape_kind = SpaceShapeKind.Ellipse;
                return true;
            case PlanToolKind.Polygon:
                shape_kind = SpaceShapeKind.Polygon;
                return true;
            default:
                shape_kind = SpaceShapeKind.Rectangle;
                return false;
        }
    }
}
