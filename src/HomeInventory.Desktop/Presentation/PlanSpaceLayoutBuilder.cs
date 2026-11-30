using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

public sealed record PlanSpaceGeometry(
    Guid Id,
    string Name,
    SpaceType Type,
    string Color,
    decimal PositionX,
    decimal PositionZ,
    decimal Width,
    decimal Depth,
    decimal RotationYDegrees,
    long Version,
    SpaceShapeKind ShapeKind = SpaceShapeKind.Rectangle,
    string ShapePoints = "",
    Guid? ParentId = null)
{
    /// <summary>Paredes locales del espacio, usadas para dibujar sus puertas.</summary>
    public IReadOnlyList<SpaceWallDto> Walls { get; init; } = [];
}

/// <summary>
/// Convierte los espacios del dominio en la geometría que dibuja el plano.
/// Las medidas se guardan siempre en centímetros y se respetan tal cual: el
/// plano no reordena ni reescala los espacios, para que las posiciones y los
/// tamaños sobrevivan al cerrar y abrir la aplicación.
/// </summary>
public static class PlanSpaceLayoutBuilder
{
    public static IReadOnlyList<PlanSpaceGeometry> Build(IReadOnlyList<SpaceDto> spaces) =>
        spaces
            .Select(space => new PlanSpaceGeometry(
                space.Id,
                space.Name,
                space.Type,
                PlanSpaceColor.Normalize(space.Color, space.Type),
                space.PositionX,
                space.PositionZ,
                space.Width,
                space.Depth,
                space.RotationYDegrees,
                space.Version,
                space.ShapeKind,
                space.ShapePoints,
                space.ParentId))
            .ToList();
}
