using System.Windows.Input;
using System.Windows.Media.Media3D;

namespace HomeInventory.Desktop.Presentation;

/// <summary>Dirección de desplazamiento de la cámara en la vista 3D.</summary>
public enum Scene3DMoveDirection
{
    Forward,
    Backward,
    Left,
    Right,
    Up,
    Down
}

/// <summary>
/// Mueve y gira la cámara de la escena 3D con el teclado. W/S avanzan y
/// retroceden sobre el plano del piso, A/D se desplazan a los lados y Q/E
/// orbitan alrededor del objetivo para girar la vista. La cámara nunca baja
/// del suelo y el objetivo se mueve con ella al desplazarse.
/// </summary>
public static class Scene3DCameraNavigator
{
    public const double step_centimeters = 30;

    public const double fast_step_multiplier = 4;

    public const double minimum_eye_height_centimeters = 10;

    public const double orbit_step_degrees = 15;

    private static readonly Vector3D world_up = new(0, 1, 0);

    /// <summary>Traduce las teclas de navegación a una dirección de movimiento.</summary>
    public static bool TryGetDirection(Key key, out Scene3DMoveDirection direction)
    {
        direction = key switch
        {
            Key.W => Scene3DMoveDirection.Forward,
            Key.S => Scene3DMoveDirection.Backward,
            Key.A => Scene3DMoveDirection.Left,
            Key.D => Scene3DMoveDirection.Right,
            _ => default
        };

        return key is Key.W or Key.S or Key.A or Key.D;
    }

    /// <summary>Traduce Q/E al giro de la vista alrededor del objetivo.</summary>
    public static bool TryGetOrbit(Key key, out double angle_degrees)
    {
        angle_degrees = key switch
        {
            Key.Q => orbit_step_degrees,
            Key.E => -orbit_step_degrees,
            _ => 0
        };

        return key is Key.Q or Key.E;
    }

    /// <summary>
    /// Mueve la cámara la distancia indicada. La altura del ojo se limita para
    /// no atravesar el piso y una distancia no positiva deja la vista igual.
    /// </summary>
    public static Scene3DCameraView Move(
        Scene3DCameraView view,
        Scene3DMoveDirection direction,
        double distance_centimeters)
    {
        if (distance_centimeters <= 0)
        {
            return view;
        }

        var delta = GetDirection(view, direction) * distance_centimeters;
        if (delta.LengthSquared < 1e-9)
        {
            return view;
        }

        var position = view.Position + delta;
        if (position.Y < minimum_eye_height_centimeters)
        {
            position.Y = minimum_eye_height_centimeters;
        }

        var applied = position - view.Position;
        return view with
        {
            Position = position,
            Target = view.Target + applied
        };
    }

    /// <summary>
    /// Gira la cámara alrededor del objetivo sobre el eje vertical, sin cambiar
    /// la altura ni la distancia. Un ángulo de cero deja la vista igual.
    /// </summary>
    public static Scene3DCameraView Orbit(Scene3DCameraView view, double angle_degrees)
    {
        if (Math.Abs(angle_degrees) < 1e-9)
        {
            return view;
        }

        var radians = angle_degrees * Math.PI / 180.0;
        var cosine = Math.Cos(radians);
        var sine = Math.Sin(radians);
        var offset = view.Position - view.Target;
        var rotated_offset = new Vector3D(
            (offset.X * cosine) + (offset.Z * sine),
            offset.Y,
            (-offset.X * sine) + (offset.Z * cosine));
        if (rotated_offset.LengthSquared > 1e-9)
        {
            rotated_offset *= offset.Length / rotated_offset.Length;
        }

        return view with { Position = view.Target + rotated_offset };
    }

    private static Vector3D GetDirection(Scene3DCameraView view, Scene3DMoveDirection direction)
    {
        if (direction == Scene3DMoveDirection.Up)
        {
            return world_up;
        }

        if (direction == Scene3DMoveDirection.Down)
        {
            return -world_up;
        }

        // W/S y A/D se mueven sobre el piso aunque la cámara esté inclinada.
        var forward = view.Target - view.Position;
        forward.Y = 0;
        if (forward.LengthSquared < 1e-9)
        {
            forward = new Vector3D(0, 0, -1);
        }
        else
        {
            forward.Normalize();
        }

        var right = Vector3D.CrossProduct(forward, world_up);
        if (right.LengthSquared < 1e-9)
        {
            right = new Vector3D(1, 0, 0);
        }
        else
        {
            right.Normalize();
        }

        return direction switch
        {
            Scene3DMoveDirection.Forward => forward,
            Scene3DMoveDirection.Backward => -forward,
            Scene3DMoveDirection.Right => right,
            Scene3DMoveDirection.Left => -right,
            _ => new Vector3D()
        };
    }
}
