using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Ajuste de columnas de un <see cref="GridView"/>: con doble clic en el
/// encabezado o en su divisor, la columna toma el ancho del texto más largo
/// que muestra en ese momento (todas las filas cargadas, no solo las
/// visibles). También evita que al arrastrar una columna quede invisible.
/// </summary>
public static class GridViewColumnFit
{
    /// <summary>Ancho mínimo al arrastrar o ajustar, para que la columna no desaparezca.</summary>
    public const double minimum_column_width = 48;

    // GridViewRowPresenter deja 6 px a cada lado de cada celda.
    private const double cell_horizontal_padding = 12;

    // Relleno horizontal del encabezado en Themes/BaseStyles.xaml (6 + 6) más el divisor.
    private const double header_horizontal_padding = 16;

    // Margen extra para que el texto no quede pegado ni se recorte por redondeo.
    private const double extra_space = 6;

    /// <summary>
    /// Propiedad de cada fila que muestra la columna (por ejemplo «SpaceName»).
    /// Se usa para medir el contenido sin depender de las filas visibles.
    /// </summary>
    public static readonly DependencyProperty MemberPathProperty =
        DependencyProperty.RegisterAttached(
            "MemberPath",
            typeof(string),
            typeof(GridViewColumnFit),
            new PropertyMetadata(null));

    public static string? GetMemberPath(DependencyObject element) =>
        (string?)element.GetValue(MemberPathProperty);

    public static void SetMemberPath(DependencyObject element, string? value) =>
        element.SetValue(MemberPathProperty, value);

    /// <summary>Lee el texto de una propiedad pública de cada fila.</summary>
    public static IReadOnlyList<string> ReadTexts(IEnumerable? items, string? member_path)
    {
        if (items is null || string.IsNullOrWhiteSpace(member_path))
        {
            return [];
        }

        var texts = new List<string>();
        foreach (var item in items)
        {
            var value = item?.GetType().GetProperty(member_path)?.GetValue(item);
            var text = Convert.ToString(value, CultureInfo.CurrentCulture);
            if (!string.IsNullOrEmpty(text))
            {
                texts.Add(text);
            }
        }

        return texts;
    }

    /// <summary>
    /// Ancho necesario para mostrar completos el encabezado y el texto más
    /// largo de las celdas, redondeado hacia arriba.
    /// </summary>
    public static double CalculateWidth(
        IEnumerable<string> cell_texts,
        string header_text,
        Typeface cell_typeface,
        double cell_font_size,
        Typeface header_typeface,
        double header_font_size,
        double pixels_per_dip)
    {
        var widest_cell = cell_texts
            .Select(text => MeasureText(text, cell_typeface, cell_font_size, pixels_per_dip))
            .DefaultIfEmpty(0)
            .Max();
        var header_width = MeasureText(header_text, header_typeface, header_font_size, pixels_per_dip);

        var width = Math.Max(widest_cell + cell_horizontal_padding, header_width + header_horizontal_padding) + extra_space;
        return Math.Max(minimum_column_width, Math.Ceiling(width));
    }

    /// <summary>Ajusta la columna al contenido actual de la lista.</summary>
    public static bool FitColumn(ListView list_view, GridViewColumn column)
    {
        ArgumentNullException.ThrowIfNull(list_view);
        ArgumentNullException.ThrowIfNull(column);

        var font_family = list_view.FontFamily;
        // Se mide en seminegrita: así también entra la columna «Elemento», que la usa.
        var cell_typeface = new Typeface(font_family, list_view.FontStyle, FontWeights.SemiBold, list_view.FontStretch);
        var header_typeface = new Typeface(font_family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var pixels_per_dip = VisualTreeHelper.GetDpi(list_view).PixelsPerDip;

        column.Width = CalculateWidth(
            ReadTexts(list_view.ItemsSource ?? list_view.Items, GetMemberPath(column)),
            Convert.ToString(column.Header, CultureInfo.CurrentCulture) ?? string.Empty,
            cell_typeface,
            list_view.FontSize,
            header_typeface,
            header_font_size: 11,
            pixels_per_dip);
        return true;
    }

    /// <summary>
    /// Si el doble clic cayó en un encabezado de columna (o en su divisor),
    /// ajusta esa columna. Devuelve si lo hizo, para marcar el evento.
    /// </summary>
    public static bool TryFitFromDoubleClick(ListView list_view, DependencyObject? original_source)
    {
        var header = FindAncestor<GridViewColumnHeader>(original_source);
        return header?.Column is { } column && FitColumn(list_view, column);
    }

    /// <summary>Corrige una columna que se arrastró por debajo del mínimo.</summary>
    public static void EnforceMinimumWidth(DependencyObject? original_source)
    {
        if (FindAncestor<GridViewColumnHeader>(original_source)?.Column is { } column
            && column.ActualWidth < minimum_column_width)
        {
            column.Width = minimum_column_width;
        }
    }

    private static double MeasureText(string text, Typeface typeface, double font_size, double pixels_per_dip) =>
        string.IsNullOrEmpty(text)
            ? 0
            : new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                font_size,
                Brushes.Black,
                pixels_per_dip).WidthIncludingTrailingWhitespace;

    private static T? FindAncestor<T>(DependencyObject? element)
        where T : DependencyObject
    {
        while (element is not null)
        {
            if (element is T match)
            {
                return match;
            }

            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }

        return null;
    }
}
