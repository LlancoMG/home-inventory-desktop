namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Pared o puerta de la escena 3D junto con la normal que apunta hacia el
/// exterior de su habitación. Esa normal decide si la caja queda entre la
/// cámara y el interior y, por lo tanto, si debe ocultarse. Los tramos de una
/// misma pared comparten los extremos de la pared completa
/// (<see cref="SpanStartX"/> a <see cref="SpanEndZ"/>) para que se oculten o
/// se muestren juntos, incluidas sus puertas, aberturas y dinteles.
/// </summary>
public sealed record Scene3DWallBox(
    Scene3DBox Box,
    Guid SpaceId,
    double OutwardX,
    double OutwardZ,
    bool IsDoor,
    bool IsOpening = false)
{
    public double SpanStartX { get; init; }

    public double SpanStartZ { get; init; }

    public double SpanEndX { get; init; }

    public double SpanEndZ { get; init; }

    public bool HasSpan =>
        Math.Abs(SpanEndX - SpanStartX) + Math.Abs(SpanEndZ - SpanStartZ) > 0.01;

    /// <summary>
    /// Indica si el tramo arranca en el piso. Solo esos tramos dejan un zócalo
    /// al recortarse; un dintel o una hoja de puerta desaparecen por completo.
    /// </summary>
    public bool StartsAtFloor =>
        Box.CenterY - (Box.Height / 2) <= Scene3DWallCulling.floor_start_tolerance_centimeters;
}

/// <summary>
/// Corte de paredes al estilo de los programas de planos 3D: las paredes que
/// tapan lo que la cámara mira se recortan a un zócalo bajo y las del fondo
/// quedan enteras, para ver el interior sin perder dónde termina cada
/// habitación. Una pared se recorta cuando la cámara está de su lado exterior
/// o cuando queda entre la cámara y el punto del piso que la cámara enfoca
/// (así se ve otra habitación a través de la pared compartida). Las puertas,
/// aberturas y dinteles siguen a su pared. El piso nunca se toca y la escena
/// no dibuja techo.
/// </summary>
public static class Scene3DWallCulling
{
    public const double minimum_outward_length = 0.0001;
    public const double face_depth_tolerance_centimeters = 0.5;

    /// <summary>Altura del zócalo que queda de una pared recortada.</summary>
    public const double cutaway_height_centimeters = 12;

    /// <summary>Margen en los extremos para decidir si la visual cruza la pared.</summary>
    public const double focus_span_margin_centimeters = 5;

    public const double floor_start_tolerance_centimeters = 1;

    /// <summary>
    /// Distancia hacia adelante que se usa como foco cuando la cámara mira por
    /// encima del horizonte y su visual no toca el piso.
    /// </summary>
    public const double horizon_focus_distance_centimeters = 400;

    /// <summary>Largo mínimo de la dirección de visión para tomarla como objetivo.</summary>
    public const double minimum_target_distance_centimeters = 1;

    /// <summary>
    /// Devuelve <c>true</c> cuando la cámara está del lado exterior de la
    /// pared. En una habitación rectangular eso oculta las dos paredes
    /// cercanas y deja las dos lejanas. Las puertas y aberturas se ocultan
    /// igual que su pared. Si no hay una normal exterior, usa la orientación
    /// de la pared para recortarla desde un lado.
    /// </summary>
    public static bool ShouldHide(
        Scene3DWallBox wall,
        double camera_x,
        double camera_z)
    {
        var (normal_x, normal_z) = GetWallNormal(wall);
        var offset_x = camera_x - wall.Box.CenterX;
        var offset_z = camera_z - wall.Box.CenterZ;
        return ((offset_x * normal_x) + (offset_z * normal_z)) > 0;
    }

    /// <summary>
    /// Igual que <see cref="ShouldHide(Scene3DWallBox, double, double)"/>,
    /// pero además recorta la pared que queda entre la cámara y el punto que
    /// enfoca. Es la regla que usa la vista.
    /// </summary>
    public static bool ShouldHide(
        Scene3DWallBox wall,
        double camera_x,
        double camera_z,
        double focus_x,
        double focus_z)
    {
        if (ShouldHide(wall, camera_x, camera_z))
        {
            return true;
        }

        var (start_x, start_z, end_x, end_z) = GetSpan(wall);
        return BlocksView(
            start_x,
            start_z,
            end_x,
            end_z,
            wall.Box.Depth / 2,
            camera_x,
            camera_z,
            focus_x,
            focus_z);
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
    /// Igual que <see cref="ShouldHideFace(Scene3DFace, double, double)"/>,
    /// pero además oculta la cara que queda entre la cámara y el foco. Las
    /// caras sin extensión conocida (figuras libres) solo usan la normal.
    /// </summary>
    public static bool ShouldHideFace(
        Scene3DFace face,
        double camera_x,
        double camera_z,
        double focus_x,
        double focus_z)
    {
        if (ShouldHideFace(face, camera_x, camera_z))
        {
            return true;
        }

        if (!double.IsFinite(face.HalfSpan))
        {
            return false;
        }

        var tangent_x = -face.OutwardZ * face.HalfSpan;
        var tangent_z = face.OutwardX * face.HalfSpan;
        return BlocksView(
            face.CenterX - tangent_x,
            face.CenterZ - tangent_z,
            face.CenterX + tangent_x,
            face.CenterZ + tangent_z,
            face_depth_tolerance_centimeters,
            camera_x,
            camera_z,
            focus_x,
            focus_z);
    }

    /// <summary>
    /// Punto que enfoca la cámara. Helix guarda el objetivo como posición más
    /// dirección de visión, así que si la dirección tiene largo se usa ese
    /// objetivo. Si no, se toma el punto del piso (Y = 0) que mira la cámara
    /// o, si la visual no baja hacia el piso, un punto fijo hacia adelante.
    /// </summary>
    public static (double X, double Z) FindFocus(
        double camera_x,
        double camera_y,
        double camera_z,
        double look_x,
        double look_y,
        double look_z)
    {
        var look_length_squared = (look_x * look_x) + (look_y * look_y) + (look_z * look_z);
        if (look_length_squared >= minimum_target_distance_centimeters * minimum_target_distance_centimeters)
        {
            return (camera_x + look_x, camera_z + look_z);
        }

        if (look_y < -1e-6 && camera_y > 0)
        {
            var distance = -camera_y / look_y;
            return (camera_x + (look_x * distance), camera_z + (look_z * distance));
        }

        var horizontal_length = Math.Sqrt((look_x * look_x) + (look_z * look_z));
        if (horizontal_length < 1e-9)
        {
            return (camera_x, camera_z);
        }

        return (
            camera_x + (look_x / horizontal_length * horizon_focus_distance_centimeters),
            camera_z + (look_z / horizontal_length * horizon_focus_distance_centimeters));
    }

    /// <summary>
    /// Indica si el segmento de pared corta la visual que va de la cámara al
    /// foco. Si el foco cae sobre la propia pared no se recorta, para que la
    /// pared enfocada siga a la vista.
    /// </summary>
    public static bool BlocksView(
        double start_x,
        double start_z,
        double end_x,
        double end_z,
        double half_thickness,
        double camera_x,
        double camera_z,
        double focus_x,
        double focus_z)
    {
        var direction_x = end_x - start_x;
        var direction_z = end_z - start_z;
        var length = Math.Sqrt((direction_x * direction_x) + (direction_z * direction_z));
        if (length < 0.01)
        {
            return false;
        }

        direction_x /= length;
        direction_z /= length;
        var camera_side = ((camera_x - start_x) * direction_z) - ((camera_z - start_z) * direction_x);
        var focus_side = ((focus_x - start_x) * direction_z) - ((focus_z - start_z) * direction_x);
        var clearance = half_thickness + face_depth_tolerance_centimeters;
        if (Math.Abs(focus_side) <= clearance
            || Math.Abs(camera_side) <= clearance
            || Math.Sign(camera_side) == Math.Sign(focus_side))
        {
            return false;
        }

        var ratio = camera_side / (camera_side - focus_side);
        var cross_x = camera_x + ((focus_x - camera_x) * ratio);
        var cross_z = camera_z + ((focus_z - camera_z) * ratio);
        var along = ((cross_x - start_x) * direction_x) + ((cross_z - start_z) * direction_z);
        return along >= -focus_span_margin_centimeters
            && along <= length + focus_span_margin_centimeters;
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

    /// <summary>
    /// Caja del zócalo que queda al recortar un tramo: misma planta, altura
    /// <see cref="cutaway_height_centimeters"/> y la misma base embebida en el
    /// piso que el tramo completo.
    /// </summary>
    public static Scene3DBox CreateCutawayBox(Scene3DWallBox wall)
    {
        var bottom = wall.Box.CenterY - (wall.Box.Height / 2);
        var top = Math.Min(wall.Box.CenterY + (wall.Box.Height / 2), cutaway_height_centimeters);
        var height = Math.Max(0.5, top - bottom);
        return wall.Box with
        {
            CenterY = bottom + (height / 2),
            Height = height
        };
    }

    private static (double StartX, double StartZ, double EndX, double EndZ) GetSpan(Scene3DWallBox wall)
    {
        if (wall.HasSpan)
        {
            return (wall.SpanStartX, wall.SpanStartZ, wall.SpanEndX, wall.SpanEndZ);
        }

        // Sin extremos guardados se usa el propio tramo: el eje X local de la
        // caja girado con la rotación Y de WPF.
        var radians = wall.Box.RotationYDegrees * Math.PI / 180;
        var half_x = Math.Cos(radians) * wall.Box.Width / 2;
        var half_z = -Math.Sin(radians) * wall.Box.Width / 2;
        return (
            wall.Box.CenterX - half_x,
            wall.Box.CenterZ - half_z,
            wall.Box.CenterX + half_x,
            wall.Box.CenterZ + half_z);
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
