namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Caja que dibuja la escena 3D de un espacio. Las medidas y el centro están
/// en centímetros, igual que el plano 2D, y el color ya viene normalizado.
/// Las cajas atenuadas representan espacios que están dentro de otro espacio
/// y el piso del nivel se dibuja como una caja fina con <see cref="IsFloor"/>.
/// Las habitaciones se dibujan abiertas por arriba (<see cref="IsRoom"/>) para
/// que el corte de paredes deje ver su interior.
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
    bool IsRoom = false);
