namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Marcador de un artículo dentro de una caja de la escena 3D. Se dibuja como
/// un cubo pequeño sobre la cara superior del contenedor para que no quede
/// oculto por sus paredes.
/// </summary>
public sealed record Scene3DItemMarker(
    Guid SpaceId,
    double CenterX,
    double CenterY,
    double CenterZ,
    double Size);
