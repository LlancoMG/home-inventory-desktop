namespace HomeInventory.Desktop.Presentation;

/// <summary>Dirección del paneo por teclado del plano 2D.</summary>
public enum PlanPanDirection
{
    Left,
    Right,
    Up,
    Down,
}

/// <summary>
/// Cálculos del viewport 2D: paneo por teclado, ajuste del zoom a la ventana y
/// límites de desplazamiento. Mantenerlos aquí permite probarlos sin abrir WPF.
/// </summary>
public static class PlanViewportCalculator
{
    public const double minimum_zoom = 0.1;
    public const double maximum_zoom = 3.0;
    public const double pan_step_pixels = 80;
    public const double fast_pan_step_pixels = 220;
    public const double space_drag_threshold_pixels = 8;

    /// <summary>
    /// Fracción de la ventana que se agrega alrededor del lienzo. Con media
    /// ventana por lado cualquier punto del plano puede llevarse al centro,
    /// como en las apps de planos, y el lienzo nunca queda pegado a una esquina.
    /// </summary>
    public const double pan_margin_factor = 0.5;

    /// <summary>Margen relativo que deja el ajuste para no pegar el contenido al borde.</summary>
    public const double fit_margin_factor = 1.06;

    public static (double HorizontalDelta, double VerticalDelta) CalculatePanDelta(
        PlanPanDirection direction,
        bool fast = false)
    {
        var step = fast ? fast_pan_step_pixels : pan_step_pixels;
        return direction switch
        {
            PlanPanDirection.Left => (-step, 0),
            PlanPanDirection.Right => (step, 0),
            PlanPanDirection.Up => (0, -step),
            PlanPanDirection.Down => (0, step),
            _ => (0, 0),
        };
    }

    public static bool ShouldStartSpaceDrag(double delta_x, double delta_y) =>
        Math.Abs(delta_x) >= space_drag_threshold_pixels
        || Math.Abs(delta_y) >= space_drag_threshold_pixels;

    /// <summary>
    /// Zoom que muestra todo el contenido sin recortarlo. Nunca acerca por
    /// encima del 100 %: para eso están los botones y la rueda.
    /// </summary>
    public static double CalculateFitZoom(
        double content_width,
        double content_height,
        double viewport_width,
        double viewport_height,
        double min_zoom = minimum_zoom,
        double max_zoom = 1.0)
    {
        if (content_width <= 0
            || content_height <= 0
            || viewport_width <= 0
            || viewport_height <= 0)
        {
            return Math.Clamp(1.0, min_zoom, max_zoom);
        }

        var zoom = Math.Min(
            viewport_width / (content_width * fit_margin_factor),
            viewport_height / (content_height * fit_margin_factor));
        return Math.Clamp(zoom, min_zoom, max_zoom);
    }

    /// <summary>
    /// Evita desplazamientos fuera del contenido: sin recortes en los bordes y
    /// sin espacio vacío cuando la ventana es más grande que el plano.
    /// </summary>
    public static (double HorizontalOffset, double VerticalOffset) ClampOffsets(
        double horizontal_offset,
        double vertical_offset,
        double canvas_width,
        double canvas_height,
        double viewport_width,
        double viewport_height)
    {
        var maximum_horizontal = Math.Max(0, canvas_width - viewport_width);
        var maximum_vertical = Math.Max(0, canvas_height - viewport_height);
        return (
            Math.Clamp(horizontal_offset, 0, maximum_horizontal),
            Math.Clamp(vertical_offset, 0, maximum_vertical));
    }

    /// <summary>Margen de paneo alrededor del lienzo para una ventana del tamaño dado.</summary>
    public static double CalculatePanMargin(double viewport_size) =>
        viewport_size > 0 ? Math.Round(viewport_size * pan_margin_factor) : 0;

    /// <summary>Desplazamiento que deja el contenido centrado en la ventana.</summary>
    public static double CalculateCenteredOffset(double extent_size, double viewport_size) =>
        Math.Max(0, (extent_size - viewport_size) / 2);
}
