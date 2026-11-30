namespace HomeInventory.Desktop.Presentation;

public readonly record struct PlanPixelRect(
    double Left,
    double Top,
    double Width,
    double Height,
    double RotationDegrees = 0);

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
        double scale,
        double origin_x = margin,
        double origin_y = margin)
    {
        var left = origin_x + ((double)position_x * scale);
        var top = origin_y + ((double)position_z * scale);
        var pixel_width = Math.Max(0, (double)width * scale);
        var pixel_height = Math.Max(0, (double)depth * scale);
        return new PlanPixelRect(left, top, pixel_width, pixel_height);
    }

    /// <summary>
    /// Rectángulo que ocupa un espacio girado alrededor de su centro. La figura
    /// puede sobresalir del rectángulo sin girar y el lienzo debe incluirla para
    /// no recortarla al desplazarse.
    /// </summary>
    public static PlanPixelRect CalculateRotatedBounds(PlanPixelRect rectangle)
    {
        var rotation = rectangle.RotationDegrees % 360.0;
        if (rotation == 0)
        {
            return rectangle;
        }

        var radians = rotation * Math.PI / 180.0;
        var cosine = Math.Abs(Math.Cos(radians));
        var sine = Math.Abs(Math.Sin(radians));
        var width = (rectangle.Width * cosine) + (rectangle.Height * sine);
        var height = (rectangle.Width * sine) + (rectangle.Height * cosine);
        var center_x = rectangle.Left + (rectangle.Width / 2.0);
        var center_y = rectangle.Top + (rectangle.Height / 2.0);
        return new PlanPixelRect(center_x - (width / 2.0), center_y - (height / 2.0), width, height);
    }

    /// <summary>
    /// Margen extra que necesita el contenido girado por encima y a la izquierda
    /// para que la rotación no quede cortada contra el borde del lienzo.
    /// </summary>
    public static (double X, double Y) CalculateRotationPadding(IEnumerable<PlanPixelRect> rectangles)
    {
        var padding_x = 0.0;
        var padding_y = 0.0;
        foreach (var rectangle in rectangles)
        {
            if (rectangle.RotationDegrees == 0)
            {
                continue;
            }

            var bounds = CalculateRotatedBounds(rectangle);
            padding_x = Math.Max(padding_x, (bounds.Width - rectangle.Width) / 2.0);
            padding_y = Math.Max(padding_y, (bounds.Height - rectangle.Height) / 2.0);
        }

        return (padding_x, padding_y);
    }

    public static (double Width, double Height) CalculateCanvasSize(
        IEnumerable<PlanPixelRect> rectangles,
        double origin_x = margin,
        double origin_y = margin)
    {
        var right = origin_x;
        var bottom = origin_y;
        foreach (var rectangle in rectangles)
        {
            var bounds = CalculateRotatedBounds(rectangle);
            right = Math.Max(right, bounds.Left + bounds.Width);
            bottom = Math.Max(bottom, bounds.Top + bounds.Height);
        }

        return (right + margin, bottom + margin);
    }

    /// <summary>Convierte píxeles del lienzo a centímetros del dominio.</summary>
    public static decimal ToCentimeters(double pixels, double scale, double origin = margin)
    {
        if (scale <= 0)
        {
            return 0;
        }

        return Math.Max(0m, Math.Round((decimal)((pixels - origin) / scale), 1));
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
        double new_zoom,
        double previous_origin_x = margin,
        double previous_origin_y = margin,
        double new_origin_x = margin,
        double new_origin_y = margin)
    {
        if (previous_zoom <= 0 || new_zoom <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(previous_zoom), "El zoom debe ser mayor que cero.");
        }

        var factor = new_zoom / previous_zoom;
        var canvas_x = horizontal_offset + pointer_x;
        var canvas_y = vertical_offset + pointer_y;
        var zoomed_x = new_origin_x + ((canvas_x - previous_origin_x) * factor);
        var zoomed_y = new_origin_y + ((canvas_y - previous_origin_y) * factor);
        return (horizontal_offset + (zoomed_x - canvas_x), vertical_offset + (zoomed_y - canvas_y));
    }
}
