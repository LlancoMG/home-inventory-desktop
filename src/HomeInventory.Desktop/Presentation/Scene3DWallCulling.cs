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
    bool IsDoor,
    bool IsOpening = false);

/// <summary>
/// Oculta las paredes que la cámara mira desde afuera, como el corte de paredes
/// de los juegos de construcción: las paredes cercanas desaparecen y las del
/// fondo quedan visibles para mostrar dónde termina la habitación. El piso no
/// participa y siempre se ve; la escena tampoco dibuja techo.
/// </summary>
public static class Scene3DWallCulling
{
    public const double minimum_outward_length = 0.0001;
    public const double face_depth_tolerance_centimeters = 0.5;

    /// <summary>
    /// Devuelve <c>true</c> cuando la cámara está del lado exterior de la pared.
    /// En una habitación rectangular eso oculta las dos paredes cercanas y deja
    /// las dos lejanas; al orbitar, el corte se actualiza solo. Si no hay una
    /// normal exterior, usa la orientación de la pared para recortarla desde un lado.
    /// </summary>
    public static bool ShouldHide(
        Scene3DWallBox wall,
        double camera_x,
        double camera_z)
    {
        if (wall.IsDoor || wall.IsOpening)
        {
            return false;
        }

        var (normal_x, normal_z) = GetWallNormal(wall);
        var offset_x = camera_x - wall.Box.CenterX;
        var offset_z = camera_z - wall.Box.CenterZ;
        return ((offset_x * normal_x) + (offset_z * normal_z)) > 0;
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

    /// <summary>
    /// Indica si una puerta o abertura ocupa el plano de una cara de habitación.
    /// En ese caso se omite la cara de referencia para que el hueco quede visible.
    /// </summary>
    public static bool IsFaceCoveredByDoor(Scene3DFace face, Scene3DWallBox wall)
    {
        if (!wall.IsDoor && !wall.IsOpening)
        {
            return false;
        }

        var (normal_x, normal_z) = GetWallNormal(wall);
        var normal_alignment =
            (face.OutwardX * normal_x) + (face.OutwardZ * normal_z);
        if (Math.Abs(normal_alignment) < 0.99)
        {
            return false;
        }

        var face_offset =
            ((wall.Box.CenterX - face.CenterX) * normal_x)
            + ((wall.Box.CenterZ - face.CenterZ) * normal_z);
        if (Math.Abs(face_offset)
            > (wall.Box.Depth / 2) + face_depth_tolerance_centimeters)
        {
            return false;
        }

        var tangent_x = -face.OutwardZ;
        var tangent_z = face.OutwardX;
        var tangent_offset =
            ((wall.Box.CenterX - face.CenterX) * tangent_x)
            + ((wall.Box.CenterZ - face.CenterZ) * tangent_z);
        var wall_half_span = wall.Box.Width / 2;
        return Math.Abs(tangent_offset)
            <= face.HalfSpan + wall_half_span + face_depth_tolerance_centimeters;
    }

    private static (double X, double Z) GetWallNormal(Scene3DWallBox wall)
    {
        var outward_length_squared =
            (wall.OutwardX * wall.OutwardX) + (wall.OutwardZ * wall.OutwardZ);
        if (outward_length_squared
            >= minimum_outward_length * minimum_outward_length)
        {
            return (wall.OutwardX, wall.OutwardZ);
        }

        var radians = wall.Box.RotationYDegrees * Math.PI / 180;
        return (Math.Sin(radians), Math.Cos(radians));
    }
}
