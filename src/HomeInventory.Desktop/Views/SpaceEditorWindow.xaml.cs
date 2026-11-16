using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Views;

public partial class SpaceEditorWindow : Window
{
    private readonly SpaceEditorContext _context;
    private readonly List<Point> _polygon_points = [];
    private bool _is_loading;

    public SpaceEditorWindow(SpaceEditorContext context)
    {
        InitializeComponent();
        _context = context;
        Loaded += OnLoaded;
    }

    public SpaceEditorResult? Result { get; private set; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _is_loading = true;
        TypeCombo.ItemsSource = _context.AllowedTypes
            .Select(type => new SpaceTypeOption(type, DisplayText.ForSpaceType(type)))
            .ToList();

        if (_context.IsEdit && _context.ExistingSpace is not null)
        {
            LoadExistingSpace(_context.ExistingSpace);
        }
        else
        {
            LoadNewSpace();
        }

        _is_loading = false;
        UpdateColorPreview();
        UpdateShapePanels();
        RenderPolygon();
        NameBox.Focus();
    }

    private void LoadNewSpace()
    {
        HeaderText.Text = "Nuevo espacio";
        ParentText.Text = $"Se creará dentro de: {_context.ParentName}";
        MovePanel.Visibility = Visibility.Collapsed;
        TypeCombo.SelectedValue = _context.SuggestedType;

        var (width, height, depth) = SpaceOptionsBuilder.SuggestDimensions(_context.SuggestedType);
        var (suggested_x, suggested_z) = SpaceOptionsBuilder.SuggestNextPosition(_context.SiblingCount);
        var position_x = _context.SuggestedPositionX ?? suggested_x;
        var position_z = _context.SuggestedPositionZ ?? suggested_z;
        WidthBox.Text = width.ToString(CultureInfo.CurrentCulture);
        HeightBox.Text = height.ToString(CultureInfo.CurrentCulture);
        DepthBox.Text = depth.ToString(CultureInfo.CurrentCulture);
        PositionXBox.Text = position_x.ToString(CultureInfo.CurrentCulture);
        PositionZBox.Text = position_z.ToString(CultureInfo.CurrentCulture);
        ColorBox.Text = SpaceOptionsBuilder.SuggestColor(_context.SuggestedType);
        SelectShape(_context.SuggestedShapeKind);
    }

    private void LoadExistingSpace(SpaceDto space)
    {
        HeaderText.Text = "Editar espacio";
        var move_targets = _context.MoveTargets ?? [];
        ParentText.Text = move_targets.Count > 0
            ? $"Editando «{space.Name}». Puedes cambiar sus datos y su ubicación."
            : $"Editando «{space.Name}». Puedes cambiar sus datos.";
        TypeCombo.SelectedValue = space.Type;
        TypeCombo.IsEnabled = false;
        TypeCombo.ToolTip = "El tipo de espacio no se puede cambiar.";

        NameBox.Text = space.Name;
        DescriptionBox.Text = space.Description;
        WidthBox.Text = space.Width.ToString(CultureInfo.CurrentCulture);
        HeightBox.Text = space.Height.ToString(CultureInfo.CurrentCulture);
        DepthBox.Text = space.Depth.ToString(CultureInfo.CurrentCulture);
        PositionXBox.Text = space.PositionX.ToString(CultureInfo.CurrentCulture);
        PositionZBox.Text = space.PositionZ.ToString(CultureInfo.CurrentCulture);
        ColorBox.Text = space.Color;

        SelectShape(space.ShapeKind);
        _polygon_points.Clear();
        foreach (var (x, y) in SpaceShape.Parse(space.ShapePoints))
        {
            _polygon_points.Add(new Point((double)x, (double)y));
        }

        if (move_targets.Count == 0)
        {
            MovePanel.Visibility = Visibility.Collapsed;
            return;
        }

        MovePanel.Visibility = Visibility.Visible;
        ParentCombo.ItemsSource = move_targets;
        ParentCombo.SelectedItem = move_targets.FirstOrDefault(option => option.Id == space.ParentId);
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        SpaceType space_type;
        if (_context.IsEdit && _context.ExistingSpace is not null)
        {
            space_type = _context.ExistingSpace.Type;
        }
        else if (TypeCombo.SelectedValue is SpaceType selected_type)
        {
            space_type = selected_type;
        }
        else
        {
            ShowValidation("Selecciona un tipo de espacio.");
            return;
        }

        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            ShowValidation("El nombre del espacio es obligatorio.");
            return;
        }

        if (!TryParsePositive(WidthBox.Text, out var width)
            || !TryParsePositive(HeightBox.Text, out var height)
            || !TryParsePositive(DepthBox.Text, out var depth))
        {
            ShowValidation("Las medidas deben ser números mayores que cero.");
            return;
        }

        if (!TryParseDecimal(PositionXBox.Text, out var position_x)
            || !TryParseDecimal(PositionZBox.Text, out var position_z))
        {
            ShowValidation("La posición debe ser un número válido.");
            return;
        }

        var color = string.IsNullOrWhiteSpace(ColorBox.Text) ? "#4F8CFF" : ColorBox.Text.Trim();
        if (!TryCreateBrush(color))
        {
            ShowValidation("El color debe tener un formato hexadecimal válido, por ejemplo #4F8CFF.");
            return;
        }

        var parent_id = _context.IsEdit
            ? (ParentCombo.SelectedItem as SpaceOption)?.Id ?? _context.ParentId
            : _context.ParentId;

        var shape_kind = SelectedShapeKind;
        var shape_points = string.Empty;
        if (shape_kind == SpaceShapeKind.Polygon)
        {
            if (_polygon_points.Count < SpaceShape.minimum_points)
            {
                ShowValidation("Dibuja al menos tres puntos para el polígono.");
                return;
            }

            shape_points = string.Join(
                ';',
                _polygon_points.Select(point => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{point.X:0.####},{point.Y:0.####}")));

            if (!SpaceShape.TryNormalize(shape_kind, shape_points, out var normalized, out var shape_error))
            {
                ShowValidation(shape_error!);
                return;
            }

            shape_points = normalized;
        }

        Result = new SpaceEditorResult(
            space_type,
            NameBox.Text.Trim(),
            DescriptionBox.Text.Trim(),
            color,
            width,
            height,
            depth,
            position_x,
            position_z,
            parent_id,
            shape_kind,
            shape_points);

        DialogResult = true;
    }

    private SpaceShapeKind SelectedShapeKind =>
        ShapeCombo.SelectedItem is ComboBoxItem { Tag: string tag }
        && Enum.TryParse<SpaceShapeKind>(tag, out var kind)
            ? kind
            : SpaceShapeKind.Rectangle;

    private void SelectShape(SpaceShapeKind kind)
    {
        foreach (var item in ShapeCombo.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is string tag
                && Enum.TryParse<SpaceShapeKind>(tag, out var candidate)
                && candidate == kind)
            {
                ShapeCombo.SelectedItem = item;
                return;
            }
        }

        ShapeCombo.SelectedIndex = 0;
    }

    private void OnShapeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_is_loading)
        {
            return;
        }

        UpdateShapePanels();
        RenderPolygon();
    }

    private void UpdateShapePanels()
    {
        if (PolygonPanel is null)
        {
            return;
        }

        var is_polygon = SelectedShapeKind == SpaceShapeKind.Polygon;
        PolygonPanel.Visibility = is_polygon ? Visibility.Visible : Visibility.Collapsed;
        if (PolygonHint is not null)
        {
            PolygonHint.Text = is_polygon
                ? $"{_polygon_points.Count} punto(s) · haz clic para agregar"
                : string.Empty;
        }
    }

    private void OnPolygonCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (SelectedShapeKind != SpaceShapeKind.Polygon
            || PolygonCanvas.ActualWidth <= 0
            || PolygonCanvas.ActualHeight <= 0)
        {
            return;
        }

        var position = e.GetPosition(PolygonCanvas);
        _polygon_points.Add(new Point(
            Math.Clamp(position.X / PolygonCanvas.ActualWidth, 0, 1),
            Math.Clamp(position.Y / PolygonCanvas.ActualHeight, 0, 1)));
        UpdateShapePanels();
        RenderPolygon();
        e.Handled = true;
    }

    private void OnPolygonUndoClick(object sender, RoutedEventArgs e)
    {
        if (_polygon_points.Count > 0)
        {
            _polygon_points.RemoveAt(_polygon_points.Count - 1);
            UpdateShapePanels();
            RenderPolygon();
        }
    }

    private void OnPolygonClearClick(object sender, RoutedEventArgs e)
    {
        _polygon_points.Clear();
        UpdateShapePanels();
        RenderPolygon();
    }

    private void OnPolygonCanvasSizeChanged(object sender, SizeChangedEventArgs e) => RenderPolygon();

    private void RenderPolygon()
    {
        if (PolygonCanvas is null)
        {
            return;
        }

        PolygonCanvas.Children.Clear();
        if (_polygon_points.Count == 0)
        {
            return;
        }

        var width = Math.Max(1, PolygonCanvas.ActualWidth);
        var height = Math.Max(1, PolygonCanvas.ActualHeight);
        var stroke = TryCreateBrush(ColorBox.Text, out var color_brush) ? color_brush : Brushes.SteelBlue;

        if (_polygon_points.Count >= 2)
        {
            var polygon = new Polygon
            {
                Stroke = stroke,
                StrokeThickness = 2,
                Fill = new SolidColorBrush(Color.FromArgb(60, 79, 140, 255))
            };

            foreach (var point in _polygon_points)
            {
                polygon.Points.Add(new Point(point.X * width, point.Y * height));
            }

            PolygonCanvas.Children.Add(polygon);
        }

        foreach (var point in _polygon_points)
        {
            var marker = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = stroke
            };

            Canvas.SetLeft(marker, (point.X * width) - 3.5);
            Canvas.SetTop(marker, (point.Y * height) - 3.5);
            PolygonCanvas.Children.Add(marker);
        }
    }

    private void UpdateColorPreview()
    {
        if (ColorPreview is null)
        {
            return;
        }

        if (TryCreateBrush(ColorBox.Text, out var brush))
        {
            ColorPreview.Background = brush;
        }
    }

    private void OnColorTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        UpdateColorPreview();

    private static bool TryCreateBrush(string? color) => TryCreateBrush(color, out _);

    private static bool TryCreateBrush(string? color, out Brush brush)
    {
        try
        {
            brush = (Brush)new BrushConverter().ConvertFromString(color ?? string.Empty)!;
            return true;
        }
        catch (FormatException)
        {
            brush = Brushes.Transparent;
            return false;
        }
        catch (NotSupportedException)
        {
            brush = Brushes.Transparent;
            return false;
        }
    }

    private void ShowValidation(string message) =>
        MessageBox.Show(this, message, "Datos incompletos", MessageBoxButton.OK, MessageBoxImage.Warning);

    private static bool TryParsePositive(string text, out decimal value) =>
        TryParseDecimal(text, out value) && value > 0;

    private static bool TryParseDecimal(string text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value)
        || decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
}
