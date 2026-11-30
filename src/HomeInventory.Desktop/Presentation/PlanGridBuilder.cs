namespace HomeInventory.Desktop.Presentation;

/// <summary>Línea de la cuadrícula del plano en píxeles del lienzo.</summary>
public readonly record struct PlanGridLine(double X1, double Y1, double X2, double Y2);

/// <summary>Cuadrícula calculada para un tamaño de lienzo y una escala concretos.</summary>
public sealed record PlanGridDefinition(
    double StepCentimeters,
    double StepPixels,
    IReadOnlyList<PlanGridLine> MinorLines,
    IReadOnlyList<PlanGridLine> MajorLines);

/// <summary>
/// Construye la cuadrícula del plano 2D. El paso en centímetros se adapta al
/// zoom para que las líneas no queden demasiado juntas ni demasiado separadas.
/// Las líneas cada cinco pasos se dibujan como principales.
/// </summary>
public static class PlanGridBuilder
{
    public const double minimum_step_pixels = 16;
    public const int major_line_interval = 5;

    private static readonly double[] step_candidates = [10, 20, 25, 50, 100, 200, 500, 1000, 2000];

    public static double ChooseStepCentimeters(double scale)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        foreach (var candidate in step_candidates)
        {
            if (candidate * scale >= minimum_step_pixels)
            {
                return candidate;
            }
        }

        return step_candidates[^1];
    }

    public static PlanGridDefinition Build(double width, double height, double scale)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "El ancho del lienzo debe ser mayor que cero.");
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), "El alto del lienzo debe ser mayor que cero.");
        }

        var step_centimeters = ChooseStepCentimeters(scale);
        var step_pixels = step_centimeters * scale;
        var origin = PlanLayoutCalculator.margin;
        var minor_lines = new List<PlanGridLine>();
        var major_lines = new List<PlanGridLine>();

        // Las líneas se alinean con el origen del dominio (posición 0 cm), que
        // el plano dibuja con un margen fijo.
        for (var index = 0; ; index++)
        {
            var x = origin + (index * step_pixels);
            if (x > width)
            {
                break;
            }

            AddLine(index, new PlanGridLine(x, 0, x, height), minor_lines, major_lines);
        }

        for (var index = 0; ; index++)
        {
            var y = origin + (index * step_pixels);
            if (y > height)
            {
                break;
            }

            AddLine(index, new PlanGridLine(0, y, width, y), minor_lines, major_lines);
        }

        return new PlanGridDefinition(step_centimeters, step_pixels, minor_lines, major_lines);
    }

    public static PlanGridDefinition BuildLocal(double width, double height, double scale)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "El ancho debe ser mayor que cero.");
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), "El alto debe ser mayor que cero.");
        }

        var step_centimeters = ChooseStepCentimeters(scale);
        var step_pixels = step_centimeters * scale;
        var minor_lines = new List<PlanGridLine>();
        var major_lines = new List<PlanGridLine>();

        for (var index = 0; ; index++)
        {
            var x = index * step_pixels;
            if (x > width)
            {
                break;
            }

            AddLine(index, new PlanGridLine(x, 0, x, height), minor_lines, major_lines);
        }

        for (var index = 0; ; index++)
        {
            var y = index * step_pixels;
            if (y > height)
            {
                break;
            }

            AddLine(index, new PlanGridLine(0, y, width, y), minor_lines, major_lines);
        }

        return new PlanGridDefinition(step_centimeters, step_pixels, minor_lines, major_lines);
    }

    private static void AddLine(
        int index,
        PlanGridLine line,
        List<PlanGridLine> minor_lines,
        List<PlanGridLine> major_lines)
    {
        if (index % major_line_interval == 0)
        {
            major_lines.Add(line);
        }
        else
        {
            minor_lines.Add(line);
        }
    }
}
