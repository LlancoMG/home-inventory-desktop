using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Caja que dibuja la escena 3D de un espacio. Las medidas y el centro están
/// en centímetros, igual que el plano 2D, y el color ya viene normalizado.
/// Los espacios anidados se dibujan opacos para conservar la profundidad.
/// Los contenedores con contenido se abren por arriba y ocultan las caras que
/// quedan delante de la cámara; el piso del nivel usa <see cref="IsFloor"/>.
/// </summary>
public sealed record Scene3DBox(
    Guid Id,
    string Name,
    double CenterX,
    double CenterY,
    double CenterZ,
    double Width,
    double Height,
    double Depth,
    double RotationYDegrees,
    string Color,
    double Opacity = 1,
    bool IsFloor = false,
    bool IsRoom = false,
    bool IsOpenContainer = false,
    int NestingDepth = 0)
{
    public SpaceShapeKind ShapeKind { get; init; } = SpaceShapeKind.Rectangle;

    public string ShapePoints { get; init; } = string.Empty;

    /// <summary>Contenedor del espacio, o <c>null</c> si cuelga del espacio visto.</summary>
    public Guid? ParentId { get; init; }
}
