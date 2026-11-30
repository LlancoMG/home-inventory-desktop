namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Pared o puerta de la escena 3D junto con la normal que apunta hacia el
/// exterior de su habitación. Esa normal decide si la caja queda entre la
/// cámara y el interior y, por lo tanto, si debe ocultarse.
/// </summary>
public sealed record Scene3DWallBox(
    Scene3DBox Box,
    Guid SpaceId,
    double OutwardX,
    double OutwardZ,
    bool IsDoor);

/// <summary>
/// Oculta las paredes que la cámara mira desde afuera, como el corte de paredes
/// de los juegos de construcción: las paredes cercanas desaparecen y las del
/// fondo quedan visibles para mostrar dónde termina la habitación. El piso no
/// participa y siempre se ve; la escena tampoco dibuja techo.
/// </summary>
public static class Scene3DWallCulling
{
    public const double minimum_outward_length = 0.0001;

    /// <summary>
    /// Devuelve <c>true</c> cuando la cámara está del lado exterior de la pared.
    /// En una habitación rectangular eso oculta las dos paredes cercanas y deja
    /// las dos lejanas; al orbitar, el corte se actualiza solo. Una pared sin
    /// normal exterior definida (por ejemplo, una que pasa por el centro) queda
    /// siempre visible.
    /// </summary>
    public static bool ShouldHide(
        Scene3DWallBox wall,
        double camera_x,
        double camera_z)
    {
        var outward_length_squared =
            (wall.OutwardX * wall.OutwardX) + (wall.OutwardZ * wall.OutwardZ);
        if (outward_length_squared
            < minimum_outward_length * minimum_outward_length)
        {
            return false;
        }

        var offset_x = camera_x - wall.Box.CenterX;
        var offset_z = camera_z - wall.Box.CenterZ;
        return ((offset_x * wall.OutwardX) + (offset_z * wall.OutwardZ)) > 0;
    }

    /// <summary>
    /// Devuelve <c>true</c> cuando la cámara está del lado exterior de una cara
    /// lateral de una habitación abierta. Se usa para ocultar las paredes
    /// cercanas de la caja de la habitación y dejar ver el interior.
    /// </summary>
    public static bool ShouldHideFace(
        Scene3DFace face,
        double camera_x,
        double camera_z)
    {
        var offset_x = camera_x - face.CenterX;
        var offset_z = camera_z - face.CenterZ;
        return ((offset_x * face.OutwardX) + (offset_z * face.OutwardZ)) > 0;
    }
}
