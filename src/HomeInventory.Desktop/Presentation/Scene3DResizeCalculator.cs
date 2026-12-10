namespace HomeInventory.Desktop.Presentation;

/// <summary>Eje local de una caja: ancho (X), alto (Y) o profundidad (Z).</summary>
public enum Scene3DAxis
{
    Width,
    Height,
    Depth
}

/// <summary>
/// Asa de redimensión en un vértice de la cara visible del mueble. Los signos
/// indican en qué vértice está, en coordenadas locales de la caja (-1 o +1).
/// </summary>
public sealed record Scene3DResizeGrip(
    Guid SpaceId,
    int SignX,
    int SignY,
    int SignZ,
    double PositionX,
    double PositionY,
    double PositionZ);

/// <summary>
/// Cálculos de las asas de redimensión del editor 3D: en qué cara del mueble
/// se dibujan, qué eje bloquea el arrastre y cómo cambia la caja. El arrastre
/// cambia una sola medida (la del eje que más se parece al movimiento del
/// mouse) aunque el puntero se desvíe; con «mantener proporciones» las tres
/// medidas escalan juntas. El vértice opuesto queda fijo y el mueble no baja
/// del suelo.
/// </summary>
public static class Scene3DResizeCalculator
{
    /// <summary>Largo mínimo, en píxeles por centímetro, para considerar un eje arrastrable.</summary>
    public const double minimum_screen_axis_length = 0.02;

    /// <summary>
    /// Vértices de la cara que más mira a la cámara. Se elige entre las seis
    /// caras según la normal local girada con la caja.
    /// </summary>
    public static IReadOnlyList<Scene3DResizeGrip> PlanHandles(
        Scene3DBox box,
        double camera_x,
        double camera_y,
        double camera_z)
    {
        var to_camera_x = camera_x - box.CenterX;
        var to_camera_y = camera_y - box.CenterY;
        var to_camera_z = camera_z - box.CenterZ;
        var (axis_x, axis_z) = LocalAxes(box.RotationYDegrees);

        // Componentes de la dirección a la cámara en los ejes locales.
        var local_x = (to_camera_x * axis_x.X) + (to_camera_z * axis_x.Z);
        var local_z = (to_camera_x * axis_z.X) + (to_camera_z * axis_z.Z);
        var scores = new[]
        {
            (Axis: Scene3DAxis.Width, Value: local_x / Math.Max(box.Width, 1)),
            (Axis: Scene3DAxis.Height, Value: to_camera_y / Math.Max(box.Height, 1)),
            (Axis: Scene3DAxis.Depth, Value: local_z / Math.Max(box.Depth, 1))
        };
        var best = scores.MaxBy(score => Math.Abs(score.Value));
        var face_sign = best.Value >= 0 ? 1 : -1;

        var handles = new List<Scene3DResizeGrip>(4);
        foreach (var first in new[] { -1, 1 })
        {
            foreach (var second in new[] { -1, 1 })
            {
                var (sign_x, sign_y, sign_z) = best.Axis switch
                {
                    Scene3DAxis.Width => (face_sign, first, second),
                    Scene3DAxis.Height => (first, face_sign, second),
                    _ => (first, second, face_sign)
                };
                var (x, y, z) = CornerPosition(box, sign_x, sign_y, sign_z);
                handles.Add(new Scene3DResizeGrip(box.Id, sign_x, sign_y, sign_z, x, y, z));
            }
        }

        return handles;
    }

    /// <summary>Posición en la escena de un vértice de la caja girada.</summary>
    public static (double X, double Y, double Z) CornerPosition(
        Scene3DBox box,
        int sign_x,
        int sign_y,
        int sign_z)
    {
        var (axis_x, axis_z) = LocalAxes(box.RotationYDegrees);
        var half_width = sign_x * box.Width / 2;
        var half_depth = sign_z * box.Depth / 2;
        return (
            box.CenterX + (axis_x.X * half_width) + (axis_z.X * half_depth),
            box.CenterY + (sign_y * box.Height / 2),
            box.CenterZ + (axis_x.Z * half_width) + (axis_z.Z * half_depth));
    }

    /// <summary>
    /// Dirección en la escena del eje local indicado (unitaria). Coincide con
    /// la rotación Y que aplica WPF a las cajas.
    /// </summary>
    public static (double X, double Y, double Z) AxisDirection(Scene3DBox box, Scene3DAxis axis)
    {
        var (axis_x, axis_z) = LocalAxes(box.RotationYDegrees);
        return axis switch
        {
            Scene3DAxis.Width => (axis_x.X, 0, axis_x.Z),
            Scene3DAxis.Height => (0, 1, 0),
            _ => (axis_z.X, 0, axis_z.Z)
        };
    }

    /// <summary>
    /// Elige el eje cuyo trazo en pantalla se parece más al arrastre. Recibe,
    /// por eje, los píxeles que avanza un centímetro en pantalla. Devuelve
    /// <c>null</c> si ningún eje se ve con largo suficiente.
    /// </summary>
    public static Scene3DAxis? ChooseAxis(
        double drag_x,
        double drag_y,
        IReadOnlyDictionary<Scene3DAxis, (double X, double Y)> screen_axes)
    {
        var drag_length = Math.Sqrt((drag_x * drag_x) + (drag_y * drag_y));
        if (drag_length < 1e-9)
        {
            return null;
        }

        Scene3DAxis? best_axis = null;
        var best_alignment = -1.0;
        foreach (var (axis, (screen_x, screen_y)) in screen_axes)
        {
            var axis_length = Math.Sqrt((screen_x * screen_x) + (screen_y * screen_y));
            if (axis_length < minimum_screen_axis_length)
            {
                continue;
            }

            var alignment = Math.Abs((drag_x * screen_x) + (drag_y * screen_y)) / (drag_length * axis_length);
            if (alignment > best_alignment)
            {
                best_alignment = alignment;
                best_axis = axis;
            }
        }

        return best_axis;
    }

    /// <summary>
    /// Centímetros que avanza el arrastre sobre el eje elegido: la proyección
    /// del movimiento del mouse sobre el trazo del eje en pantalla.
    /// </summary>
    public static double DragDistance(double drag_x, double drag_y, (double X, double Y) screen_axis)
    {
        var length_squared = (screen_axis.X * screen_axis.X) + (screen_axis.Y * screen_axis.Y);
        return length_squared < minimum_screen_axis_length * minimum_screen_axis_length
            ? 0
            : ((drag_x * screen_axis.X) + (drag_y * screen_axis.Y)) / length_squared;
    }

    /// <summary>
    /// Cambia la caja arrastrando el vértice <paramref name="handle"/> una
    /// distancia en centímetros sobre <paramref name="axis"/> (positiva hacia
    /// el lado positivo del eje local). El vértice opuesto queda fijo. Con
    /// <paramref name="keep_proportions"/> las tres medidas escalan igual.
    /// </summary>
    public static Scene3DBox Resize(
        Scene3DBox start,
        Scene3DResizeGrip handle,
        Scene3DAxis axis,
        double distance_centimeters,
        bool keep_proportions)
    {
        var minimum = Scene3DSceneBuilder.minimum_side_centimeters;
        var sign = SignFor(handle, axis);
        var start_size = SizeFor(start, axis);
        var requested = start_size + (distance_centimeters * sign);

        // Un vértice inferior no puede llevar el mueble por debajo del suelo.
        if (axis == Scene3DAxis.Height && sign < 0)
        {
            var top = start.CenterY + (start.Height / 2);
            requested = Math.Min(requested, top);
        }

        var new_size = Math.Max(minimum, requested);
        if (!keep_proportions)
        {
            return ApplySize(start, handle, axis, new_size);
        }

        var factor = start_size > 0 ? new_size / start_size : 1;
        factor = Math.Max(
            factor,
            Math.Max(minimum / start.Width, Math.Max(minimum / start.Height, minimum / start.Depth)));
        if (handle.SignY < 0)
        {
            var top = start.CenterY + (start.Height / 2);
            factor = Math.Min(factor, top / Math.Max(start.Height, 1e-9));
        }

        var resized = ApplySize(start, handle, Scene3DAxis.Width, start.Width * factor);
        resized = ApplySize(resized, handle, Scene3DAxis.Height, start.Height * factor);
        return ApplySize(resized, handle, Scene3DAxis.Depth, start.Depth * factor);
    }

    public static double SizeFor(Scene3DBox box, Scene3DAxis axis) => axis switch
    {
        Scene3DAxis.Width => box.Width,
        Scene3DAxis.Height => box.Height,
        _ => box.Depth
    };

    private static int SignFor(Scene3DResizeGrip handle, Scene3DAxis axis) => axis switch
    {
        Scene3DAxis.Width => handle.SignX,
        Scene3DAxis.Height => handle.SignY,
        _ => handle.SignZ
    };

    /// <summary>Aplica una medida nueva manteniendo fija la cara opuesta al vértice.</summary>
    private static Scene3DBox ApplySize(
        Scene3DBox box,
        Scene3DResizeGrip handle,
        Scene3DAxis axis,
        double new_size)
    {
        var sign = SignFor(handle, axis);
        var shift = (new_size - SizeFor(box, axis)) / 2 * sign;
        var (direction_x, direction_y, direction_z) = AxisDirection(box, axis);
        var moved = box with
        {
            CenterX = box.CenterX + (direction_x * shift),
            CenterY = box.CenterY + (direction_y * shift),
            CenterZ = box.CenterZ + (direction_z * shift)
        };
        return axis switch
        {
            Scene3DAxis.Width => moved with { Width = new_size },
            Scene3DAxis.Height => moved with { Height = new_size },
            _ => moved with { Depth = new_size }
        };
    }

    /// <summary>
    /// Ejes locales X y Z girados con la rotación Y de WPF: un giro positivo
    /// lleva X hacia -Z.
    /// </summary>
    private static ((double X, double Z) AxisX, (double X, double Z) AxisZ) LocalAxes(double rotation_y_degrees)
    {
        var radians = rotation_y_degrees * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        return ((cos, -sin), (sin, cos));
    }
}
