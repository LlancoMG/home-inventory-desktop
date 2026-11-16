using System.Windows.Media;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.ViewModels;

public sealed class PlanSpaceViewModel : ObservableObject
{
    public const double minimum_detailed_width = 90;
    public const double minimum_detailed_height = 56;

    private double _left;
    private double _top;
    private double _width;
    private double _height;
    private double _scale = 1;
    private Geometry _shape_geometry = Geometry.Empty;
    private bool _show_details = true;
    private bool _is_selected;
    private bool _is_drop_target;
    private bool _is_search_result;
    private decimal _position_x;
    private decimal _position_z;
    private decimal _width_centimeters;
    private decimal _depth_centimeters;
    private decimal _rotation_y_degrees;
    private decimal _committed_position_x;
    private decimal _committed_position_z;
    private decimal _committed_width_centimeters;
    private decimal _committed_depth_centimeters;
    private decimal _committed_rotation_y_degrees;

    public PlanSpaceViewModel(PlanSpaceGeometry geometry)
    {
        Id = geometry.Id;
        Name = geometry.Name;
        Type = geometry.Type;
        Color = geometry.Color;
        _position_x = geometry.PositionX;
        _position_z = geometry.PositionZ;
        _width_centimeters = geometry.Width;
        _depth_centimeters = geometry.Depth;
        _rotation_y_degrees = NormalizeRotation(geometry.RotationYDegrees);
        ShapeKind = geometry.ShapeKind;
        ShapePoints = geometry.ShapePoints;
        Version = geometry.Version;
        MarkLayoutCommitted();
    }

    public Guid Id { get; }

    public string Name { get; }

    public SpaceType Type { get; }

    public string Color { get; }

    /// <summary>Figura con la que se dibuja el espacio.</summary>
    public SpaceShapeKind ShapeKind { get; }

    /// <summary>Contorno normalizado del polígono.</summary>
    public string ShapePoints { get; }

    /// <summary>
    /// Nivel de anidamiento dentro del plano: 0 para los hijos directos del
    /// espacio actual y mayor para los espacios contenidos en ellos.
    /// </summary>
    public int NestingLevel { get; init; }

    /// <summary>
    /// Un espacio anidado se dibuja como referencia y no se puede arrastrar
    /// desde la vista general.
    /// </summary>
    public bool IsNested => NestingLevel > 0;

    /// <summary>Los espacios anidados son solo de referencia y no se editan.</summary>
    public bool IsInteractive => !IsNested;

    public long Version { get; private set; }

    public decimal PositionX
    {
        get => _position_x;
        private set => SetProperty(ref _position_x, value);
    }

    public decimal PositionZ
    {
        get => _position_z;
        private set => SetProperty(ref _position_z, value);
    }

    public decimal WidthCentimeters
    {
        get => _width_centimeters;
        private set
        {
            if (SetProperty(ref _width_centimeters, value))
            {
                OnPropertyChanged(nameof(SizeLabel));
            }
        }
    }

    public decimal DepthCentimeters
    {
        get => _depth_centimeters;
        private set
        {
            if (SetProperty(ref _depth_centimeters, value))
            {
                OnPropertyChanged(nameof(SizeLabel));
            }
        }
    }

    public decimal RotationYDegrees
    {
        get => _rotation_y_degrees;
        private set
        {
            if (SetProperty(ref _rotation_y_degrees, value))
            {
                OnPropertyChanged(nameof(RotationAngle));
            }
        }
    }

    /// <summary>Ángulo para el <c>RotateTransform</c> del plano (0 a 359,99).</summary>
    public double RotationAngle => (double)RotationYDegrees;

    public string TypeLabel => DisplayText.ForSpaceType(Type);

    public string Icon => DisplayText.IconForSpaceType(Type);

    public string SizeLabel =>
        $"{DisplayText.ForQuantity(WidthCentimeters)} × {DisplayText.ForQuantity(DepthCentimeters)} cm";

    public string RotationLabel =>
        RotationYDegrees == 0 ? string.Empty : $"{DisplayText.ForQuantity(RotationYDegrees)}°";

    public string ForegroundColor => PlanSpaceColor.ForegroundFor(Color);

    public string ToolTipText =>
        $"{Icon} {Name}\n{TypeLabel} · {SizeLabel}\nArrastra para mover (Alt: sin imán) · suelta un artículo para moverlo · tiradores para redimensionar y rotar · doble clic para abrir";

    public string AccessibleName => $"{Name}, {TypeLabel}, {SizeLabel}";

    public bool IsSelected
    {
        get => _is_selected;
        set => SetProperty(ref _is_selected, value);
    }

    /// <summary>Resalta el espacio mientras se arrastra un artículo encima.</summary>
    public bool IsDropTarget
    {
        get => _is_drop_target;
        set => SetProperty(ref _is_drop_target, value);
    }

    /// <summary>Indica si el tipo de espacio puede guardar artículos.</summary>
    public bool AcceptsItems => SpaceOptionsBuilder.IsStorable(Type);

    /// <summary>
    /// Resalta el espacio que contiene el artículo elegido en el buscador.
    /// </summary>
    public bool IsSearchResult
    {
        get => _is_search_result;
        set => SetProperty(ref _is_search_result, value);
    }

    public bool HasUncommittedMovement =>
        PositionX != _committed_position_x || PositionZ != _committed_position_z;

    public bool HasUncommittedLayout =>
        HasUncommittedMovement
        || WidthCentimeters != _committed_width_centimeters
        || DepthCentimeters != _committed_depth_centimeters
        || RotationYDegrees != _committed_rotation_y_degrees;

    /// <summary>Último diseño guardado, para la pila de deshacer.</summary>
    public PlanLayoutSnapshot CommittedLayout =>
        new(
            Id,
            _committed_position_x,
            _committed_position_z,
            _committed_width_centimeters,
            _committed_depth_centimeters,
            _committed_rotation_y_degrees);

    public bool ShowDetails
    {
        get => _show_details;
        private set => SetProperty(ref _show_details, value);
    }

    public double Left
    {
        get => _left;
        private set => SetProperty(ref _left, value);
    }

    public double Top
    {
        get => _top;
        private set => SetProperty(ref _top, value);
    }

    public double Width
    {
        get => _width;
        private set => SetProperty(ref _width, value);
    }

    public double Height
    {
        get => _height;
        private set => SetProperty(ref _height, value);
    }

    /// <summary>Figura en píxeles que rellena y delimita el espacio.</summary>
    public Geometry ShapeGeometry
    {
        get => _shape_geometry;
        private set => SetProperty(ref _shape_geometry, value);
    }

    public void ApplyScale(double scale)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        _scale = scale;
        ApplyGeometry();
    }

    /// <summary>
    /// Mueve el espacio en centímetros y actualiza su rectángulo sin tocar la
    /// posición guardada; el movimiento se confirma al persistirlo.
    /// </summary>
    public void MoveToCentimeters(decimal position_x, decimal position_z)
    {
        PositionX = Math.Max(0m, position_x);
        PositionZ = Math.Max(0m, position_z);
        ApplyGeometry();
    }

    /// <summary>
    /// Aplica en vivo el resultado del redimensionado (posición y medidas en
    /// centímetros) sin confirmarlo todavía.
    /// </summary>
    public void ApplyResize(decimal position_x, decimal position_z, decimal width, decimal depth)
    {
        PositionX = position_x;
        PositionZ = position_z;
        WidthCentimeters = width;
        DepthCentimeters = depth;
        ApplyGeometry();
    }

    /// <summary>Aplica en vivo un giro en grados sin confirmarlo todavía.</summary>
    public void ApplyRotation(decimal rotation_y_degrees)
    {
        RotationYDegrees = NormalizeRotation(rotation_y_degrees);
        ApplyGeometry();
    }

    /// <summary>
    /// Aplica el diseño completo (posición, medidas y giro) como estado visible
    /// tras un guardado correcto.
    /// </summary>
    public void ApplyLayout(
        decimal position_x,
        decimal position_z,
        decimal width,
        decimal depth,
        decimal rotation_y_degrees)
    {
        PositionX = position_x;
        PositionZ = position_z;
        WidthCentimeters = width;
        DepthCentimeters = depth;
        RotationYDegrees = NormalizeRotation(rotation_y_degrees);
        ApplyGeometry();
    }

    public void MarkLayoutCommitted()
    {
        _committed_position_x = PositionX;
        _committed_position_z = PositionZ;
        _committed_width_centimeters = WidthCentimeters;
        _committed_depth_centimeters = DepthCentimeters;
        _committed_rotation_y_degrees = RotationYDegrees;
    }

    /// <summary>Confirma solo la posición (lo usa el arrastre para mover).</summary>
    public void MarkPositionCommitted()
    {
        _committed_position_x = PositionX;
        _committed_position_z = PositionZ;
    }

    /// <summary>Devuelve solo la posición a la última guardada.</summary>
    public void RevertPosition()
    {
        PositionX = _committed_position_x;
        PositionZ = _committed_position_z;
        ApplyGeometry();
    }

    /// <summary>
    /// Devuelve el espacio a la última posición, medidas y giro guardados (por
    /// ejemplo, si el guardado falla o se cancela el arrastre).
    /// </summary>
    public void RevertLayout()
    {
        PositionX = _committed_position_x;
        PositionZ = _committed_position_z;
        WidthCentimeters = _committed_width_centimeters;
        DepthCentimeters = _committed_depth_centimeters;
        RotationYDegrees = _committed_rotation_y_degrees;
        ApplyGeometry();
    }

    public void ApplyVersion(long version) => Version = version;

    private void ApplyGeometry()
    {
        var rectangle = PlanLayoutCalculator.Calculate(
            PositionX,
            PositionZ,
            WidthCentimeters,
            DepthCentimeters,
            _scale);

        Left = rectangle.Left;
        Top = rectangle.Top;
        Width = rectangle.Width;
        Height = rectangle.Height;
        ShapeGeometry = PlanShapeGeometryBuilder.Build(
            ShapeKind,
            ShapePoints,
            rectangle.Width,
            rectangle.Height);
        ShowDetails = rectangle.Width >= minimum_detailed_width
            && rectangle.Height >= minimum_detailed_height;
    }

    private static decimal NormalizeRotation(decimal rotation_y_degrees)
    {
        var normalized = rotation_y_degrees % 360m;
        return normalized < 0 ? normalized + 360m : normalized;
    }
}
