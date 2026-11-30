using System.Windows.Input;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Paso continuo aplicado a la cámara: centímetros hacia adelante, centímetros
/// hacia la derecha y grados de órbita. Los valores ya incluyen el tiempo
/// transcurrido y la suavidad del arranque y la frenada.
/// </summary>
public readonly record struct Scene3DCameraStep(
    double ForwardCentimeters,
    double RightCentimeters,
    double OrbitDegrees)
{
    public bool HasMovement =>
        Math.Abs(ForwardCentimeters) > 0 || Math.Abs(RightCentimeters) > 0;

    public bool HasOrbit => Math.Abs(OrbitDegrees) > 0;

    public bool IsActive => HasMovement || HasOrbit;
}

/// <summary>
/// Convierte las teclas mantenidas en un desplazamiento continuo con arranque
/// y frenada suaves. No toca la cámara: la vista aplica el paso resultante.
/// Así el movimiento no depende del autorepeat del sistema y puede probarse
/// sin ventana.
/// </summary>
public sealed class Scene3DCameraMotion
{
    public const double move_speed_centimeters_per_second = 220;

    public const double fast_move_multiplier = 3;

    public const double orbit_speed_degrees_per_second = 80;

    public const double fast_orbit_multiplier = 2;

    /// <summary>Constante de tiempo de la rampa de velocidad, en segundos.</summary>
    public const double smoothing_seconds = 0.09;

    /// <summary>Tope del tiempo de un cuadro para evitar saltos tras un bloqueo.</summary>
    public const double maximum_elapsed_seconds = 0.1;

    private const double idle_threshold = 0.001;

    private readonly HashSet<Key> _keys = [];
    private double _forward;
    private double _right;
    private double _orbit;

    /// <summary>Indica si sigue habiendo alguna tecla de navegación mantenida.</summary>
    public bool HasKeys => _keys.Count > 0;

    /// <summary>Indica si la velocidad aún no llegó a cero.</summary>
    public bool IsSettling => _forward != 0 || _right != 0 || _orbit != 0;

    public static bool IsNavigationKey(Key key) =>
        key is Key.W or Key.S or Key.A or Key.D or Key.Q or Key.E;

    /// <summary>Registra una tecla mantenida. Devuelve <c>false</c> si no navega.</summary>
    public bool Press(Key key)
    {
        if (!IsNavigationKey(key))
        {
            return false;
        }

        _keys.Add(key);
        return true;
    }

    /// <summary>Quita una tecla mantenida. Devuelve si estaba registrada.</summary>
    public bool Release(Key key) => _keys.Remove(key);

    /// <summary>Olvida las teclas y detiene la velocidad de inmediato.</summary>
    public void Reset()
    {
        _keys.Clear();
        _forward = 0;
        _right = 0;
        _orbit = 0;
    }

    /// <summary>
    /// Calcula el paso del cuadro. <paramref name="elapsed_seconds"/> se limita
    /// para que una pausa larga no produzca un salto; <paramref name="fast"/>
    /// activa el multiplicador de Mayús.
    /// </summary>
    public Scene3DCameraStep Advance(double elapsed_seconds, bool fast)
    {
        var elapsed = double.IsFinite(elapsed_seconds)
            ? Math.Clamp(elapsed_seconds, 0, maximum_elapsed_seconds)
            : 0;

        var target_forward = Axis(_keys.Contains(Key.W), _keys.Contains(Key.S));
        var target_right = Axis(_keys.Contains(Key.D), _keys.Contains(Key.A));
        Normalize(ref target_forward, ref target_right);
        var target_orbit = Axis(_keys.Contains(Key.Q), _keys.Contains(Key.E));

        _forward = Smooth(_forward, target_forward, elapsed);
        _right = Smooth(_right, target_right, elapsed);
        _orbit = Smooth(_orbit, target_orbit, elapsed);

        var move_multiplier = fast ? fast_move_multiplier : 1;
        var orbit_multiplier = fast ? fast_orbit_multiplier : 1;
        return new Scene3DCameraStep(
            _forward * move_speed_centimeters_per_second * move_multiplier * elapsed,
            _right * move_speed_centimeters_per_second * move_multiplier * elapsed,
            _orbit * orbit_speed_degrees_per_second * orbit_multiplier * elapsed);
    }

    private static double Axis(bool positive, bool negative) =>
        (positive ? 1 : 0) - (negative ? 1 : 0);

    private static void Normalize(ref double forward, ref double right)
    {
        var length = Math.Sqrt((forward * forward) + (right * right));
        if (length <= 1)
        {
            return;
        }

        forward /= length;
        right /= length;
    }

    private static double Smooth(double current, double target, double elapsed)
    {
        if (elapsed <= 0)
        {
            return current;
        }

        var blend = 1 - Math.Exp(-elapsed / smoothing_seconds);
        var next = current + ((target - current) * blend);
        return target == 0 && Math.Abs(next) < idle_threshold ? 0 : next;
    }
}
