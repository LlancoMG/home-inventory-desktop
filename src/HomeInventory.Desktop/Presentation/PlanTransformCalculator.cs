namespace HomeInventory.Desktop.Presentation;

/// <summary>Nueva posición y medidas tras arrastrar un tirador de esquina.</summary>
public readonly record struct PlanResizeResult(
    decimal PositionX,
    decimal PositionZ,
    decimal Width,
    decimal Depth);

/// <summary>
/// Calcula el redimensionado y el giro de un espacio del plano. Trabaja en
/// centímetros y en el sistema de ejes del lienzo (X a la derecha, Z hacia
/// abajo), por lo que una rotación positiva se ve en sentido horario.
/// </summary>
public static class PlanTransformCalculator
{
    public const decimal minimum_size_centimeters = 10m;
    public const double rotation_step_degrees = 15;

    /// <summary>
    /// Calcula el nuevo rectángulo al arrastrar una esquina. La esquina opuesta
    /// queda fija aunque el espacio esté girado.
    /// </summary>
    public static PlanResizeResult CalculateResize(
        decimal position_x,
        decimal position_z,
        decimal width,
        decimal depth,
        decimal rotation_y_degrees,
        string handle,
        double delta_x_pixels,
        double delta_z_pixels,
        double scale,
        double grid_step_centimeters,
        bool snap_to_grid = true)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        if (handle is not ("NW" or "NE" or "SW" or "SE"))
        {
            throw new ArgumentException("El tirador debe ser una esquina (NW, NE, SW o SE).", nameof(handle));
        }

        var radians = (double)rotation_y_degrees * Math.PI / 180d;
        var cosine = Math.Cos(radians);
        var sine = Math.Sin(radians);

        var half_width = (double)width / 2;
        var half_depth = (double)depth / 2;
        var center_x = (double)position_x + half_width;
        var center_z = (double)position_z + half_depth;

        var dragged_sign_x = handle.Contains('E', StringComparison.Ordinal) ? 1d : -1d;
        var dragged_sign_z = handle.Contains('S', StringComparison.Ordinal) ? 1d : -1d;
        var anchor_sign_x = -dragged_sign_x;
        var anchor_sign_z = -dragged_sign_z;

        var anchor_local_x = anchor_sign_x * half_width;
        var anchor_local_z = anchor_sign_z * half_depth;
        var anchor_world_x = center_x + RotateX(anchor_local_x, anchor_local_z, cosine, sine);
        var anchor_world_z = center_z + RotateZ(anchor_local_x, anchor_local_z, cosine, sine);

        var dragged_local_x = dragged_sign_x * half_width;
        var dragged_local_z = dragged_sign_z * half_depth;
        var dragged_world_x = center_x
            + RotateX(dragged_local_x, dragged_local_z, cosine, sine)
            + (delta_x_pixels / scale);
        var dragged_world_z = center_z
            + RotateZ(dragged_local_x, dragged_local_z, cosine, sine)
            + (delta_z_pixels / scale);

        // Vector ancla → puntero llevado al marco local del rectángulo.
        var vector_x = dragged_world_x - anchor_world_x;
        var vector_z = dragged_world_z - anchor_world_z;
        var local_x = (vector_x * cosine) + (vector_z * sine);
        var local_z = (-vector_x * sine) + (vector_z * cosine);

        var new_width = SizeFrom(local_x, grid_step_centimeters, snap_to_grid);
        var new_depth = SizeFrom(local_z, grid_step_centimeters, snap_to_grid);
        var new_half_width = (double)new_width / 2;
        var new_half_depth = (double)new_depth / 2;

        // El rectángulo crece desde el ancla hacia el puntero; si el puntero
        // cruza el ancla, el giro del signo lo mantiene bajo el cursor.
        var final_sign_x = local_x < 0 ? -1d : 1d;
        var final_sign_z = local_z < 0 ? -1d : 1d;

        var new_center_x = anchor_world_x
            + RotateX(final_sign_x * new_half_width, final_sign_z * new_half_depth, cosine, sine);
        var new_center_z = anchor_world_z
            + RotateZ(final_sign_x * new_half_width, final_sign_z * new_half_depth, cosine, sine);

        return new PlanResizeResult(
            Math.Round((decimal)(new_center_x - new_half_width), 2),
            Math.Round((decimal)(new_center_z - new_half_depth), 2),
            new_width,
            new_depth);
    }

    public static double AngleDegrees(double center_x, double center_z, double point_x, double point_z) =>
        Math.Atan2(point_z - center_z, point_x - center_x) * 180d / Math.PI;

    /// <summary>
    /// Calcula el giro a partir del ángulo del puntero respecto al centro. Se
    /// toma el ángulo inicial para que el tirador no salte al empezar y el
    /// resultado se imanta a pasos de 15 grados dentro de 0 a 359,99.
    /// </summary>
    public static decimal CalculateRotation(
        decimal start_rotation_degrees,
        double start_angle_degrees,
        double current_angle_degrees,
        double step_degrees = rotation_step_degrees)
    {
        if (step_degrees <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(step_degrees), "El paso de rotación debe ser mayor que cero.");
        }

        var delta = NormalizeAngle(current_angle_degrees - start_angle_degrees);
        var raw = (double)start_rotation_degrees + delta;
        var snapped = Math.Round(raw / step_degrees, MidpointRounding.AwayFromZero) * step_degrees;
        var normalized = snapped % 360;
        if (normalized < 0)
        {
            normalized += 360;
        }

        return Math.Round((decimal)normalized, 2);
    }

    private static decimal SizeFrom(double local_size, double grid_step_centimeters, bool snap_to_grid)
    {
        var size = Math.Abs(local_size);
        var rounded = snap_to_grid
            ? PlanSnapCalculator.SnapPosition(size, grid_step_centimeters)
            : Math.Round((decimal)size, 1);
        return Math.Max(minimum_size_centimeters, rounded);
    }

    private static double NormalizeAngle(double angle)
    {
        var normalized = ((angle + 180d) % 360d + 360d) % 360d - 180d;
        return normalized;
    }

    private static double RotateX(double x, double z, double cosine, double sine) =>
        (x * cosine) - (z * sine);

    private static double RotateZ(double x, double z, double cosine, double sine) =>
        (x * sine) + (z * cosine);
}
