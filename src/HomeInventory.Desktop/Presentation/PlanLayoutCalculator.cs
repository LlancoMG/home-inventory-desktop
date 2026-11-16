namespace HomeInventory.Desktop.Presentation;

public readonly record struct PlanPixelRect(double Left, double Top, double Width, double Height);

/// <summary>
/// Convierte centímetros del dominio a píxeles del plano 2D.
/// Se usa X como eje horizontal y Z como eje vertical (vista desde arriba).
/// </summary>
public static class PlanLayoutCalculator
{
    public const double margin = 24;

    /// <summary>
    /// Convierte centímetros a píxeles sin topes por eje: así la figura
    /// conserva su proporción real al acercar o alejar el plano.
    /// </summary>
    public static PlanPixelRect Calculate(
        decimal position_x,
        decimal position_z,
        decimal width,
        decimal depth,
        double scale)
    {
        var left = margin + ((double)position_x * scale);
        var top = margin + ((double)position_z * scale);
        var pixel_width = Math.Max(0, (double)width * scale);
        var pixel_height = Math.Max(0, (double)depth * scale);
        return new PlanPixelRect(left, top, pixel_width, pixel_height);
    }

    public static (double Width, double Height) CalculateCanvasSize(IEnumerable<PlanPixelRect> rectangles)
    {
        var right = margin;
        var bottom = margin;
        foreach (var rectangle in rectangles)
        {
            right = Math.Max(right, rectangle.Left + rectangle.Width);
            bottom = Math.Max(bottom, rectangle.Top + rectangle.Height);
        }

        return (right + margin, bottom + margin);
    }

    public const double minimum_scale_bar_pixels = 40;
    public const double maximum_scale_bar_pixels = 120;

    private static readonly double[] scale_bar_candidates =
        [10, 20, 25, 50, 100, 200, 500, 1000, 2000];

    /// <summary>
    /// Elige un tramo de la barra de escala que se lea bien en píxeles y lo
    /// devuelve en centímetros reales del dominio.
    /// </summary>
    public static (double Centimeters, double Pixels) CalculateScaleBar(double scale)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        foreach (var candidate in scale_bar_candidates)
        {
            var pixels = candidate * scale;
            if (pixels >= minimum_scale_bar_pixels && pixels <= maximum_scale_bar_pixels)
            {
                return (candidate, pixels);
            }
        }

        var fallback = scale_bar_candidates.FirstOrDefault(candidate =>
            candidate * scale >= minimum_scale_bar_pixels);
        if (fallback == 0)
        {
            fallback = scale_bar_candidates[^1];
        }

        return (fallback, fallback * scale);
    }

    /// <summary>
    /// Calcula los desplazamientos del <c>ScrollViewer</c> para que el punto
    /// bajo el cursor se mantenga en el mismo lugar del plano al cambiar el zoom.
    /// </summary>
    public static (double HorizontalOffset, double VerticalOffset) CalculateZoomedOffsets(
        double horizontal_offset,
        double vertical_offset,
        double pointer_x,
        double pointer_y,
        double previous_zoom,
        double new_zoom)
    {
        if (previous_zoom <= 0 || new_zoom <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(previous_zoom), "El zoom debe ser mayor que cero.");
        }

        var factor = new_zoom / previous_zoom;
        var canvas_x = horizontal_offset + pointer_x;
        var canvas_y = vertical_offset + pointer_y;
        var zoomed_x = margin + ((canvas_x - margin) * factor);
        var zoomed_y = margin + ((canvas_y - margin) * factor);
        return (horizontal_offset + (zoomed_x - canvas_x), vertical_offset + (zoomed_y - canvas_y));
    }
}
