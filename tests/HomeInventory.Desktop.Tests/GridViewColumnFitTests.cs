using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Columnas de la tabla de contenido: redimensionables arrastrando el divisor
/// del encabezado y ajustables al contenido con doble clic.
/// </summary>
public sealed class GridViewColumnFitTests
{
    public sealed record TableRow(string Name, int? Quantity);

    [Fact]
    public void ReadTexts_ReadsTheMemberOfEveryRow_AndSkipsEmptyValues()
    {
        var rows = new object?[] { new TableRow("Leche", 2), new TableRow("", null), null, new TableRow("Arroz", 10) };

        Assert.Equal(["Leche", "Arroz"], GridViewColumnFit.ReadTexts(rows, nameof(TableRow.Name)));
        Assert.Equal(["2", "10"], GridViewColumnFit.ReadTexts(rows, nameof(TableRow.Quantity)));
        Assert.Empty(GridViewColumnFit.ReadTexts(rows, "PropiedadInexistente"));
        Assert.Empty(GridViewColumnFit.ReadTexts(rows, null));
        Assert.Empty(GridViewColumnFit.ReadTexts(null, nameof(TableRow.Name)));
    }

    [Fact]
    public void CalculateWidth_FitsTheLongestText_TheHeader_AndTheMinimum()
    {
        var typeface = new Typeface("Segoe UI");
        double Width(string[] texts, string header) =>
            GridViewColumnFit.CalculateWidth(texts, header, typeface, 12, typeface, 11, 1);

        var short_width = Width(["Sal"], "X");
        var long_width = Width(["Sal", "Leche descremada en polvo de larga duración"], "X");
        var header_width = Width(["a"], "Encabezado bastante largo para la columna");

        Assert.Equal(GridViewColumnFit.minimum_column_width, Width([], ""));
        Assert.Equal(GridViewColumnFit.minimum_column_width, short_width);
        Assert.True(long_width > 200, $"Ancho calculado: {long_width}");
        Assert.True(header_width > 150, $"Ancho calculado: {header_width}");
        Assert.Equal(Math.Ceiling(long_width), long_width);
    }

    [Fact]
    public void TableHeader_HasADraggableGripper_AndDoubleClickFitsTheColumn()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var (window, list_view, column) = CreateTable(
                    [new TableRow("Sal", 1), new TableRow("Leche descremada en polvo de larga duración", 2)]);
                var header = FindHeader(list_view, column)
                    ?? throw new InvalidOperationException("No se encontró el encabezado de la columna.");
                var gripper = header.Template.FindName("PART_HeaderGripper", header) as Thumb
                    ?? throw new InvalidOperationException("El encabezado no tiene divisor para redimensionar.");
                Assert.Equal(Visibility.Visible, gripper.Visibility);

                Assert.Equal(60, column.Width);
                Assert.True(GridViewColumnFit.TryFitFromDoubleClick(list_view, gripper));
                Assert.True(column.Width > 200, $"Ancho tras el ajuste: {column.Width}");

                // Un clic fuera del encabezado no cambia nada.
                Assert.False(GridViewColumnFit.TryFitFromDoubleClick(list_view, list_view));
                Assert.False(GridViewColumnFit.TryFitFromDoubleClick(list_view, null));

                // Arrastrar por debajo del mínimo deja la columna en el mínimo.
                column.Width = 5;
                list_view.UpdateLayout();
                GridViewColumnFit.EnforceMinimumWidth(gripper);
                Assert.Equal(GridViewColumnFit.minimum_column_width, column.Width);
                window.Close();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    private static (Window Window, ListView ListView, GridViewColumn Column) CreateTable(IReadOnlyList<TableRow> rows)
    {
        var resources = new ResourceDictionary();
        resources.MergedDictionaries.Add(LoadDictionary("Themes/Dark.xaml"));
        resources.MergedDictionaries.Add(LoadDictionary("Themes/BaseStyles.xaml"));

        var column = new GridViewColumn { Header = "Elemento", Width = 60, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(TableRow.Name)) };
        GridViewColumnFit.SetMemberPath(column, nameof(TableRow.Name));
        var grid_view = new GridView();
        grid_view.Columns.Add(column);
        var list_view = new ListView { View = grid_view, ItemsSource = rows, FontSize = 12 };
        var window = new Window { Resources = resources, Content = list_view, Width = 600, Height = 300 };

        list_view.Measure(new Size(600, 300));
        list_view.Arrange(new Rect(0, 0, 600, 300));
        list_view.UpdateLayout();
        return (window, list_view, column);
    }

    private static ResourceDictionary LoadDictionary(string relative_path) =>
        (ResourceDictionary)System.Windows.Application.LoadComponent(
            new Uri($"/HomeInventory.Desktop;component/{relative_path}", UriKind.Relative));

    private static GridViewColumnHeader? FindHeader(DependencyObject parent, GridViewColumn column)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is GridViewColumnHeader header && header.Column == column)
            {
                return header;
            }

            var found = FindHeader(child, column);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static T? FindDescendant<T>(DependencyObject parent, string name)
        where T : FrameworkElement
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T match && match.Name == name)
            {
                return match;
            }

            var found = FindDescendant<T>(child, name);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }
}
