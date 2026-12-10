using HomeInventory.Application.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Imanes de la herramienta Paredes, al estilo de las apps de planos
/// (Sweet Home 3D, Floorplanner, RoomSketcher):
/// <list type="number">
/// <item>el final se une al extremo de una pared existente si cae cerca;</item>
/// <item>si no, el ángulo se ajusta en pasos de 15° (0° y 90° quedan rectos
/// aunque la mano se desvíe) y la longitud se redondea según el zoom;</item>
/// <item>la pared se detiene justo donde cruza otra pared cercana;</item>
/// <item>una pared horizontal o vertical se alinea con los extremos de las
/// demás paredes para cerrar habitaciones a escuadra.</item>
/// </list>
/// Con el imán apagado (<c>Alt</c>) el punto sigue al puntero.
/// </summary>
public static class PlanWallSnapCalculator
{
    public const double angle_step_degrees = 15;
    private const double minimum_length_step_centimeters = 1;
    private const double maximum_length_step_centimeters = 10;
    private const double length_step_divisor = 10;
    private const double minimum_ray_distance_centimeters = 0.5;
    private const double axis_tolerance = 1e-9;
    private const double corner_angle_degrees = 30;
    private const double on_wall_tolerance_centimeters = 0.5;

    /// <summary>
    /// Paso de redondeo de la longitud: una décima de la cuadrícula visible,
    /// entre 1 y 10 cm. Al acercar el zoom se puede medir más fino.
    /// </summary>
    public static double LengthStepFor(double grid_step_centimeters) =>
        Math.Clamp(
            grid_step_centimeters / length_step_divisor,
            minimum_length_step_centimeters,
            maximum_length_step_centimeters);

    /// <summary>
    /// Inicio de la pared: se une a una pared existente si cae cerca y, si no,
    /// se redondea al paso de longitud para que las medidas salgan redondas.
    /// </summary>
    public static PlanWallPoint ResolveStart(
        double pointer_x_pixels,
        double pointer_y_pixels,
        IReadOnlyList<SpaceWallDto> walls,
        double scale,
        double origin_x,
        double origin_y,
        double grid_step_centimeters,
        bool use_magnetism = true)
    {
        var point = PlanWallPlacementCalculator.ResolvePoint(
            pointer_x_pixels,
            pointer_y_pixels,
            walls,
            scale,
            origin_x,
            origin_y);
        if (point.IsSnapped || !use_magnetism)
        {
            return point;
        }

        var step = LengthStepFor(grid_step_centimeters);
        return CreatePoint(
            Math.Round((double)point.X / step) * step,
            Math.Round((double)point.Z / step) * step,
            is_snapped: false,
            is_endpoint: false,
            scale,
            origin_x,
            origin_y);
    }

    /// <summary>Final de la pared que sale de <paramref name="start"/> hacia el puntero.</summary>
    public static PlanWallPoint ResolveEnd(
        PlanWallPoint start,
        double pointer_x_pixels,
        double pointer_y_pixels,
        IReadOnlyList<SpaceWallDto> walls,
        double scale,
        double origin_x,
        double origin_y,
        double grid_step_centimeters,
        bool use_magnetism = true)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(walls);

        var raw = PlanWallPlacementCalculator.ResolvePoint(
            pointer_x_pixels,
            pointer_y_pixels,
            walls,
            scale,
            origin_x,
            origin_y);
        if (raw.IsEndpoint || !use_magnetism)
        {
            return raw;
        }

        var start_x = (double)start.X;
        var start_z = (double)start.Z;
        var pointer_x = (pointer_x_pixels - origin_x) / scale;
        var pointer_z = (pointer_y_pixels - origin_y) / scale;
        var delta_x = pointer_x - start_x;
        var delta_z = pointer_z - start_z;
        var raw_length = Math.Sqrt((delta_x * delta_x) + (delta_z * delta_z));
        if (raw_length < 0.001)
        {
            return raw;
        }

        var (direction_x, direction_z) = SnapDirection(delta_x, delta_z);
        var step = LengthStepFor(grid_step_centimeters);
        var length = Math.Max(step, Math.Round(raw_length / step) * step);
        var tolerance = PlanWallPlacementCalculator.SnapToleranceCentimeters(scale);

        var is_snapped = false;
        if (FindWallCrossing(start_x, start_z, direction_x, direction_z, length, tolerance, walls)
            is double crossing)
        {
            length = crossing;
            is_snapped = true;
        }
        else if (FindAlignment(start_x, start_z, direction_x, direction_z, length, tolerance, walls)
            is double aligned)
        {
            length = aligned;
        }

        var end_x = start_x + (direction_x * length);
        var end_z = start_z + (direction_z * length);

        // Un final que cae sobre otra pared (por ejemplo, al trazar a lo largo
        // de ella) queda unido aunque el rayo no la cruce.
        is_snapped = is_snapped || IsOnWall(end_x, end_z, walls);
        return CreatePoint(
            end_x,
            end_z,
            is_snapped,
            is_endpoint: false,
            scale,
            origin_x,
            origin_y);
    }

    /// <summary>
    /// Ajusta la dirección al múltiplo de 15° más cercano. Los ejes se devuelven
    /// exactos (sin restos de coma flotante) para que la pared quede recta.
    /// </summary>
    public static (double X, double Z) SnapDirection(double delta_x, double delta_z)
    {
        var angle = Math.Atan2(delta_z, delta_x) * 180 / Math.PI;
        var snapped = Math.Round(angle / angle_step_degrees) * angle_step_degrees;
        var normalized = ((snapped % 360) + 360) % 360;
        return normalized switch
        {
            0 => (1, 0),
            90 => (0, 1),
            180 => (-1, 0),
            270 => (0, -1),
            _ => (Math.Cos(snapped * Math.PI / 180), Math.Sin(snapped * Math.PI / 180)),
        };
    }

    /// <summary>
    /// Distancia a la que el rayo de la pared cruza otra pared, si ese cruce
    /// está cerca del final propuesto.
    /// </summary>
    private static double? FindWallCrossing(
        double start_x,
        double start_z,
        double direction_x,
        double direction_z,
        double length,
        double tolerance,
        IReadOnlyList<SpaceWallDto> walls)
    {
        double? best = null;
        foreach (var wall in walls)
        {
            var segment_x = (double)(wall.EndX - wall.StartX);
            var segment_z = (double)(wall.EndZ - wall.StartZ);
            var denominator = (direction_x * segment_z) - (direction_z * segment_x);
            if (Math.Abs(denominator) < axis_tolerance)
            {
                continue;
            }

            var offset_x = (double)wall.StartX - start_x;
            var offset_z = (double)wall.StartZ - start_z;
            var ray_distance = ((offset_x * segment_z) - (offset_z * segment_x)) / denominator;
            var segment_parameter = ((offset_x * direction_z) - (offset_z * direction_x)) / denominator;
            if (ray_distance < minimum_ray_distance_centimeters
                || segment_parameter < 0
                || segment_parameter > 1
                || Math.Abs(ray_distance - length) > tolerance)
            {
                continue;
            }

            if (best is null || Math.Abs(ray_distance - length) < Math.Abs(best.Value - length))
            {
                best = ray_distance;
            }
        }

        return best is double value ? Math.Round(value, 1) : null;
    }

    /// <summary>
    /// En paredes horizontales o verticales, la longitud que deja el final a la
    /// misma altura o columna que el extremo de otra pared.
    /// </summary>
    private static double? FindAlignment(
        double start_x,
        double start_z,
        double direction_x,
        double direction_z,
        double length,
        double tolerance,
        IReadOnlyList<SpaceWallDto> walls)
    {
        var is_horizontal = Math.Abs(direction_z) < axis_tolerance;
        var is_vertical = Math.Abs(direction_x) < axis_tolerance;
        if (!is_horizontal && !is_vertical)
        {
            return null;
        }

        double? best = null;
        foreach (var (x, z) in FindCorners(walls))
        {
            Consider(x, z);
        }

        return best;

        void Consider(double x, double z)
        {
            var candidate = is_horizontal
                ? (x - start_x) * direction_x
                : (z - start_z) * direction_z;
            if (candidate < minimum_ray_distance_centimeters
                || Math.Abs(candidate - length) > tolerance)
            {
                return;
            }

            if (best is null || Math.Abs(candidate - length) < Math.Abs(best.Value - length))
            {
                best = candidate;
            }
        }
    }

    /// <summary>
    /// Esquinas a las que vale la pena alinearse: extremos libres y uniones
    /// donde las paredes cambian de dirección al menos 30°. Así los tramos
    /// cortos de una pared curva (una habitación ovalada) no actúan como imán.
    /// </summary>
    private static List<(double X, double Z)> FindCorners(IReadOnlyList<SpaceWallDto> walls)
    {
        var directions_by_point = new Dictionary<(double X, double Z), List<(double X, double Z)>>();
        foreach (var wall in walls)
        {
            var start = ((double)wall.StartX, (double)wall.StartZ);
            var end = ((double)wall.EndX, (double)wall.EndZ);
            AddDirection(start, end.Item1 - start.Item1, end.Item2 - start.Item2);
            AddDirection(end, start.Item1 - end.Item1, start.Item2 - end.Item2);
        }

        var corners = new List<(double X, double Z)>();
        foreach (var (point, directions) in directions_by_point)
        {
            if (directions.Count == 1 || HasSharpTurn(directions))
            {
                corners.Add(point);
            }
        }

        return corners;

        void AddDirection((double X, double Z) point, double delta_x, double delta_z)
        {
            var length = Math.Sqrt((delta_x * delta_x) + (delta_z * delta_z));
            if (length < axis_tolerance)
            {
                return;
            }

            var key = (Math.Round(point.X, 1), Math.Round(point.Z, 1));
            if (!directions_by_point.TryGetValue(key, out var list))
            {
                list = [];
                directions_by_point[key] = list;
            }

            list.Add((delta_x / length, delta_z / length));
        }
    }

    private static bool HasSharpTurn(List<(double X, double Z)> directions)
    {
        // Dos tramos que siguen casi en línea recta forman un ángulo cercano a
        // 180° (producto escalar cercano a -1); una esquina real se aparta más.
        var straight_limit = -Math.Cos(corner_angle_degrees * Math.PI / 180);
        for (var first = 0; first < directions.Count; first++)
        {
            for (var second = first + 1; second < directions.Count; second++)
            {
                var dot = (directions[first].X * directions[second].X)
                    + (directions[first].Z * directions[second].Z);
                if (dot > straight_limit)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsOnWall(double x, double z, IReadOnlyList<SpaceWallDto> walls)
    {
        foreach (var wall in walls)
        {
            var start_x = (double)wall.StartX;
            var start_z = (double)wall.StartZ;
            var delta_x = (double)wall.EndX - start_x;
            var delta_z = (double)wall.EndZ - start_z;
            var length_squared = (delta_x * delta_x) + (delta_z * delta_z);
            if (length_squared <= 0)
            {
                continue;
            }

            var parameter = Math.Clamp(
                (((x - start_x) * delta_x) + ((z - start_z) * delta_z)) / length_squared,
                0,
                1);
            var closest_x = start_x + (delta_x * parameter);
            var closest_z = start_z + (delta_z * parameter);
            var distance_x = x - closest_x;
            var distance_z = z - closest_z;
            if ((distance_x * distance_x) + (distance_z * distance_z)
                <= on_wall_tolerance_centimeters * on_wall_tolerance_centimeters)
            {
                return true;
            }
        }

        return false;
    }

    private static PlanWallPoint CreatePoint(
        double x,
        double z,
        bool is_snapped,
        bool is_endpoint,
        double scale,
        double origin_x,
        double origin_y)
    {
        var rounded_x = (decimal)Math.Round(x, 1);
        var rounded_z = (decimal)Math.Round(z, 1);
        var (pixel_x, pixel_y) = PlanWallPlacementCalculator.ToPixels(
            rounded_x,
            rounded_z,
            scale,
            origin_x,
            origin_y);
        return new PlanWallPoint(rounded_x, rounded_z, pixel_x, pixel_y, is_snapped, is_endpoint);
    }
}
