using System.Windows.Media.Media3D;

namespace HomeInventory.Desktop.Presentation;

/// <summary>Posición, objetivo y vector «arriba» de la cámara de la escena 3D.</summary>
public sealed record Scene3DCameraView(Point3D Position, Point3D Target, Vector3D UpDirection);

/// <summary>
/// Calcula encuadres para la escena 3D: uno general que contiene todas las
/// cajas y otro de aproximación a una caja concreta. También interpola entre
/// dos encuadres para que la ventana pueda animar el vuelo de la cámara sin
/// que la lógica dependa de WPF.
/// </summary>
public static class Scene3DCameraPlanner
{
    public const double default_field_of_view_degrees = 45;

    /// <summary>
    /// Planos de recorte de la cámara. Un plano cercano demasiado pequeño
    /// desperdicia precisión del búfer de profundidad y hace parpadear las
    /// superficies casi coplanares; uno lejano razonable evita lo mismo sin
    /// recortar la escena.
    /// </summary>
    public const double near_plane_centimeters = 10;

    public const double far_plane_centimeters = 50_000;

    public const double default_extent_centimeters = 200;

    public const double frame_margin_factor = 1.35;

    public const double minimum_focus_extent_centimeters = 40;

    public const int flight_duration_milliseconds = 550;

    private static readonly Vector3D view_direction = new(1, 0.8, 1);

    public static Scene3DCameraView Plan(IReadOnlyList<Scene3DBox> boxes)
    {
        if (boxes.Count == 0)
        {
            return CreateView(new Point3D(0, 0, 0), default_extent_centimeters);
        }

        var min_x = double.MaxValue;
        var min_y = double.MaxValue;
        var min_z = double.MaxValue;
        var max_x = double.MinValue;
        var max_y = double.MinValue;
        var max_z = double.MinValue;

        foreach (var box in boxes)
        {
            min_x = Math.Min(min_x, box.CenterX - (box.Width / 2));
            min_y = Math.Min(min_y, box.CenterY - (box.Height / 2));
            min_z = Math.Min(min_z, box.CenterZ - (box.Depth / 2));
            max_x = Math.Max(max_x, box.CenterX + (box.Width / 2));
            max_y = Math.Max(max_y, box.CenterY + (box.Height / 2));
            max_z = Math.Max(max_z, box.CenterZ + (box.Depth / 2));
        }

        var target = new Point3D(
            (min_x + max_x) / 2,
            (min_y + max_y) / 2,
            (min_z + max_z) / 2);

        var width = max_x - min_x;
        var height = max_y - min_y;
        var depth = max_z - min_z;
        var diagonal = Math.Sqrt((width * width) + (height * height) + (depth * depth));

        return CreateView(target, Math.Max(diagonal, default_extent_centimeters));
    }

    /// <summary>
    /// Encuadre de aproximación a una caja: apunta a su centro y usa su
    /// diagonal como extensión, con un mínimo para que una caja pequeña no
    /// quede pegada a la cámara.
    /// </summary>
    public static Scene3DCameraView PlanFor(Scene3DBox box)
    {
        var width = box.Width;
        var height = box.Height;
        var depth = box.Depth;
        var diagonal = Math.Sqrt((width * width) + (height * height) + (depth * depth));

        return CreateView(
            new Point3D(box.CenterX, box.CenterY, box.CenterZ),
            Math.Max(diagonal, minimum_focus_extent_centimeters));
    }

    /// <summary>
    /// Interpola posición, objetivo y vector «arriba» con una curva suave.
    /// Un progreso fuera de [0, 1] se recorta para que la animación no se pase
    /// del encuadre de destino.
    /// </summary>
    public static Scene3DCameraView Interpolate(
        Scene3DCameraView from,
        Scene3DCameraView to,
        double progress)
    {
        var clamped = Math.Clamp(progress, 0, 1);
        var eased = clamped * clamped * (3 - (2 * clamped));

        return new Scene3DCameraView(
            Lerp(from.Position, to.Position, eased),
            Lerp(from.Target, to.Target, eased),
            Lerp(from.UpDirection, to.UpDirection, eased));
    }

    public static double DistanceFor(double extent_centimeters)
    {
        var half_field_of_view = default_field_of_view_degrees / 2 * Math.PI / 180;
        return extent_centimeters / 2 / Math.Tan(half_field_of_view) * frame_margin_factor;
    }

    private static Point3D Lerp(Point3D from, Point3D to, double progress) =>
        new(
            from.X + ((to.X - from.X) * progress),
            from.Y + ((to.Y - from.Y) * progress),
            from.Z + ((to.Z - from.Z) * progress));

    private static Vector3D Lerp(Vector3D from, Vector3D to, double progress) =>
        new(
            from.X + ((to.X - from.X) * progress),
            from.Y + ((to.Y - from.Y) * progress),
            from.Z + ((to.Z - from.Z) * progress));

    private static Scene3DCameraView CreateView(Point3D target, double extent_centimeters)
    {
        var direction = view_direction;
        direction.Normalize();
        var position = target + (direction * DistanceFor(extent_centimeters));
        return new Scene3DCameraView(position, target, new Vector3D(0, 1, 0));
    }
}
