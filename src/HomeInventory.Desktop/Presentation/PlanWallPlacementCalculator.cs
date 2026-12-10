using System.Globalization;
using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Punto de una pared de la herramienta del plano, en centímetros locales y
/// en píxeles del lienzo. <see cref="IsEndpoint"/> indica que se enganchó al
/// extremo de una pared existente; <see cref="IsSnapped"/> que se enganchó a
/// cualquier punto de una pared.
/// </summary>
public sealed record PlanWallPoint(
    decimal X,
    decimal Z,
    double PixelX,
    double PixelY,
    bool IsSnapped,
    bool IsEndpoint);

/// <summary>Línea de vista previa y posición de la etiqueta de medidas.</summary>
public sealed record PlanWallPreview(
    double X1,
    double Y1,
    double X2,
    double Y2,
    double Thickness,
    double LabelX,
    double LabelY,
    bool IsValid);

/// <summary>Pared que se creará al confirmar el segundo clic.</summary>
public sealed record PlanWallDraft(
    PlanWallPoint Start,
    PlanWallPoint End,
    decimal Length,
    double AngleDegrees,
    PlanWallPreview Preview,
    bool IsValid,
    string LengthLabel,
    string AngleLabel,
    string Hint);

/// <summary>
/// Calcula la pared que se dibuja con dos clics. El primer clic fija el inicio
/// y el segundo el final; ambos se enganchan a los extremos o al cuerpo de las
/// paredes existentes, priorizando los extremos. La vista previa y las medidas
/// se comparten entre el dibujo y las pruebas.
/// </summary>
public static class PlanWallPlacementCalculator
{
    public const decimal default_wall_thickness_centimeters = 8m;
    public const decimal default_wall_height_centimeters = 250m;
    public const double snap_pixels = 18;
    private const double minimum_snap_centimeters = 8;
    private const double maximum_snap_centimeters = 40;
    private const double minimum_preview_thickness_pixels = 2;
    private const double label_width_pixels = 96;
    private const double label_height_pixels = 30;
    private const double label_offset_pixels = 20;

    /// <summary>
    /// Convierte el puntero a centímetros locales y lo engancha a la pared
    /// existente más cercana. Los extremos tienen prioridad sobre el cuerpo de
    /// la pared cuando el clic cae dentro de la tolerancia.
    /// </summary>
    public static PlanWallPoint ResolvePoint(
        double pointer_x_pixels,
        double pointer_y_pixels,
        IReadOnlyList<SpaceWallDto> walls,
        double scale,
        double origin_x,
        double origin_y)
    {
        ArgumentNullException.ThrowIfNull(walls);

        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        var pointer_x = (pointer_x_pixels - origin_x) / scale;
        var pointer_y = (pointer_y_pixels - origin_y) / scale;
        var tolerance = SnapToleranceCentimeters(scale);

        var endpoint = FindClosestEndpoint(walls, pointer_x, pointer_y);
        if (endpoint.Distance <= tolerance)
        {
            return CreatePoint(
                RoundCoordinate(endpoint.X),
                RoundCoordinate(endpoint.Z),
                is_snapped: true,
                is_endpoint: true,
                scale,
                origin_x,
                origin_y);
        }

        var projection = FindClosestProjection(walls, pointer_x, pointer_y);
        if (projection.Distance <= tolerance)
        {
            return CreatePoint(
                RoundCoordinate(projection.X),
                RoundCoordinate(projection.Z),
                is_snapped: true,
                is_endpoint: false,
                scale,
                origin_x,
                origin_y);
        }

        return CreatePoint(
            RoundCoordinate(pointer_x),
            RoundCoordinate(pointer_y),
            is_snapped: false,
            is_endpoint: false,
            scale,
            origin_x,
            origin_y);
    }

    /// <summary>
    /// Calcula la longitud, el ángulo y la vista previa de la pared que va del
    /// inicio al final. El ángulo se mide en sentido antihorario desde la
    /// derecha del plano (0° a la derecha, 90° arriba).
    /// </summary>
    public static PlanWallDraft CalculateDraft(
        PlanWallPoint start,
        PlanWallPoint end,
        double scale,
        double origin_x,
        double origin_y)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);

        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        var length = SpaceOpeningRules.CalculateLength(start.X, start.Z, end.X, end.Z);
        var angle = CalculateAngle(start, end);
        var is_valid = length >= SpaceOpeningRules.minimum_wall_length_centimeters
            && length <= SpaceOpeningRules.maximum_wall_length_centimeters;
        var start_pixel = ToPixels(start.X, start.Z, scale, origin_x, origin_y);
        var end_pixel = ToPixels(end.X, end.Z, scale, origin_x, origin_y);
        var (label_x, label_y) = CalculateLabel(start_pixel, end_pixel);
        var thickness = Math.Max(
            minimum_preview_thickness_pixels,
            (double)default_wall_thickness_centimeters * scale);
        var preview = new PlanWallPreview(
            start_pixel.X,
            start_pixel.Y,
            end_pixel.X,
            end_pixel.Y,
            thickness,
            label_x,
            label_y,
            is_valid);
        var length_label = $"{length.ToString("0.#", CultureInfo.CurrentCulture)} cm";
        var angle_label = $"{angle.ToString("0.#", CultureInfo.CurrentCulture)}°";

        return new PlanWallDraft(
            start,
            end,
            length,
            angle,
            preview,
            is_valid,
            length_label,
            angle_label,
            BuildHint(length, length_label, angle_label, is_valid, start, end));
    }

    /// <summary>Distancia de enganche en centímetros: unos 18 px de pantalla, entre 8 y 40 cm.</summary>
    public static double SnapToleranceCentimeters(double scale) =>
        Math.Clamp(snap_pixels / scale, minimum_snap_centimeters, maximum_snap_centimeters);

    /// <summary>Convierte centímetros locales a píxeles del lienzo.</summary>
    public static (double X, double Y) ToPixels(
        decimal x,
        decimal z,
        double scale,
        double origin_x,
        double origin_y) =>
        (origin_x + ((double)x * scale), origin_y + ((double)z * scale));

    private static string BuildHint(
        decimal length,
        string length_label,
        string angle_label,
        bool is_valid,
        PlanWallPoint start,
        PlanWallPoint end)
    {
        if (length < SpaceOpeningRules.minimum_wall_length_centimeters)
        {
            return $"La pared debe medir al menos {SpaceOpeningRules.minimum_wall_length_centimeters} cm.";
        }

        if (length > SpaceOpeningRules.maximum_wall_length_centimeters)
        {
            return $"La pared no puede superar {SpaceOpeningRules.maximum_wall_length_centimeters} cm.";
        }

        if (!is_valid)
        {
            return "La pared no es válida.";
        }

        var joined = start.IsSnapped || end.IsSnapped;
        return joined
            ? $"Pared de {length_label} a {angle_label}. Unida a una pared existente; haz clic para crearla."
            : $"Pared de {length_label} a {angle_label}. Haz clic para crearla.";
    }

    private static double CalculateAngle(PlanWallPoint start, PlanWallPoint end)
    {
        // El eje Z del plano crece hacia abajo; se invierte para que el ángulo
        // positivo represente el sentido antihorario habitual en un plano.
        var delta_x = (double)(end.X - start.X);
        var delta_z = (double)(end.Z - start.Z);
        var angle = Math.Atan2(-delta_z, delta_x) * 180 / Math.PI;
        angle %= 360;
        if (angle < 0)
        {
            angle += 360;
        }

        // Evita que un -0 se muestre como "-0°".
        if (angle == 0)
        {
            angle = 0;
        }

        return Math.Round(angle, 1);
    }

    private static (double X, double Y) CalculateLabel(
        (double X, double Y) start,
        (double X, double Y) end)
    {
        var mid_x = (start.X + end.X) / 2;
        var mid_y = (start.Y + end.Y) / 2;
        var delta_x = end.X - start.X;
        var delta_y = end.Y - start.Y;
        var length = Math.Sqrt((delta_x * delta_x) + (delta_y * delta_y));
        if (length < 0.001)
        {
            return (
                mid_x - (label_width_pixels / 2),
                mid_y - label_height_pixels - 8);
        }

        var normal_x = -delta_y / length;
        var normal_y = delta_x / length;
        if (normal_y > 0)
        {
            normal_x = -normal_x;
            normal_y = -normal_y;
        }

        return (
            mid_x + (normal_x * label_offset_pixels) - (label_width_pixels / 2),
            mid_y + (normal_y * label_offset_pixels) - (label_height_pixels / 2));
    }

    private static PlanWallPoint CreatePoint(
        decimal x,
        decimal z,
        bool is_snapped,
        bool is_endpoint,
        double scale,
        double origin_x,
        double origin_y)
    {
        var (pixel_x, pixel_y) = ToPixels(x, z, scale, origin_x, origin_y);
        return new PlanWallPoint(x, z, pixel_x, pixel_y, is_snapped, is_endpoint);
    }

    private static decimal RoundCoordinate(double value) =>
        (decimal)Math.Round(value, 1);

    private static (double X, double Z, double Distance) FindClosestEndpoint(
        IReadOnlyList<SpaceWallDto> walls,
        double pointer_x,
        double pointer_z)
    {
        var best = (X: 0.0, Z: 0.0, Distance: double.MaxValue);
        foreach (var wall in walls)
        {
            ConsiderEndpoint((double)wall.StartX, (double)wall.StartZ);
            ConsiderEndpoint((double)wall.EndX, (double)wall.EndZ);
        }

        return best;

        void ConsiderEndpoint(double x, double z)
        {
            var distance = Distance(pointer_x, pointer_z, x, z);
            if (distance < best.Distance)
            {
                best = (x, z, distance);
            }
        }
    }

    private static (double X, double Z, double Distance) FindClosestProjection(
        IReadOnlyList<SpaceWallDto> walls,
        double pointer_x,
        double pointer_z)
    {
        var best = (X: 0.0, Z: 0.0, Distance: double.MaxValue);
        foreach (var wall in walls)
        {
            var start_x = (double)wall.StartX;
            var start_z = (double)wall.StartZ;
            var delta_x = (double)(wall.EndX - wall.StartX);
            var delta_z = (double)(wall.EndZ - wall.StartZ);
            var length_squared = (delta_x * delta_x) + (delta_z * delta_z);
            if (length_squared <= 0)
            {
                continue;
            }

            var parameter = (((pointer_x - start_x) * delta_x) + ((pointer_z - start_z) * delta_z))
                / length_squared;
            parameter = Math.Clamp(parameter, 0, 1);
            var x = start_x + (delta_x * parameter);
            var z = start_z + (delta_z * parameter);
            var distance = Distance(pointer_x, pointer_z, x, z);
            if (distance < best.Distance)
            {
                best = (x, z, distance);
            }
        }

        return best;
    }

    private static double Distance(double x1, double z1, double x2, double z2)
    {
        var delta_x = x2 - x1;
        var delta_z = z2 - z1;
        return Math.Sqrt((delta_x * delta_x) + (delta_z * delta_z));
    }
}
