using System.Collections.ObjectModel;
using System.Windows.Media;
using HomeInventory.Application.Spaces;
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
    private double _origin_x = PlanLayoutCalculator.margin;
    private double _origin_y = PlanLayoutCalculator.margin;
    private Geometry _shape_geometry = Geometry.Empty;
    private Geometry _boundary_geometry = Geometry.Empty;
    private readonly IReadOnlyList<SpaceWallDto> _walls;
    private bool _show_details = true;
    private bool _is_selected;
    private bool _is_drop_target;
    private bool _is_reparent_target;
    private bool _is_search_result;
    private bool _is_on_search_path;
    private bool _is_search_dimmed;
    private int _item_count;
    private PlanBadgeSeverity _badge_severity;
    private string _badge_tool_tip = string.Empty;
    private bool _is_pickable = true;
    private bool _is_door_placement_target;
    private bool _is_door_placement_invalid;
    private bool _is_edit_enabled = true;
    private bool _is_nested_edit_enabled;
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
        ParentId = geometry.ParentId;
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
        _walls = geometry.Walls ?? [];
        Version = geometry.Version;
        MarkLayoutCommitted();
    }

    public Guid Id { get; }

    public Guid? ParentId { get; }

    public string Name { get; }

    public SpaceType Type { get; }

    public string Color { get; }

    public string BoundaryColor => "#FFFFFF";

    public Geometry BoundaryGeometry
    {
        get => _boundary_geometry;
        private set => SetProperty(ref _boundary_geometry, value);
    }

    /// <summary>Figura con la que se dibuja el espacio.</summary>
    public SpaceShapeKind ShapeKind { get; }

    /// <summary>Contorno normalizado del polígono.</summary>
    public string ShapePoints { get; }

    /// <summary>Paredes guardadas del espacio, en coordenadas locales.</summary>
    public IReadOnlyList<SpaceWallDto> Walls => _walls;

    /// <summary>
    /// Hojas de las puertas dibujadas dentro de la figura de este espacio,
    /// ya convertidas a píxeles locales. La rotación la aporta el propio
    /// contenedor del espacio en el plano.
    /// </summary>
    public ObservableCollection<PlanDoorLeaf> Doors { get; } = [];

    /// <summary>
    /// Tramos macizos de las paredes del espacio, ya convertidos a píxeles
    /// locales. Se dibujan dentro del contenedor para que el giro de la
    /// habitación arrastre también sus paredes.
    /// </summary>
    public ObservableCollection<PlanWallLine> WallLines { get; } = [];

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

    /// <summary>Indica si el espacio acepta edición desde el plano actual.</summary>
    public bool IsEditEnabled
    {
        get => _is_edit_enabled;
        set
        {
            if (SetProperty(ref _is_edit_enabled, value))
            {
                OnPropertyChanged(nameof(IsInteractive));
            }
        }
    }

    public bool IsNestedEditEnabled
    {
        get => _is_nested_edit_enabled;
        set
        {
            if (SetProperty(ref _is_nested_edit_enabled, value))
            {
                OnPropertyChanged(nameof(IsInteractive));
            }
        }
    }

    /// <summary>Los espacios fuera del foco son solo de referencia.</summary>
    public bool IsInteractive => IsEditEnabled && (!IsNested || IsNestedEditEnabled);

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
        $"{Icon} {Name}\n{TypeLabel} · {SizeLabel}\nArrastra para mover o suéltalo sobre otro espacio compatible para cambiarlo de contenedor (Alt: sin imán) · suelta un artículo para moverlo · tiradores para redimensionar y rotar · doble clic para abrir";

    public string AccessibleName => $"{Name}, {TypeLabel}, {SizeLabel}";

    /// <summary>Superficie real según la figura: rectángulo, óvalo o polígono.</summary>
    public decimal AreaSquareMeters
    {
        get
        {
            var rectangle = WidthCentimeters * DepthCentimeters / 10000m;
            return ShapeKind switch
            {
                SpaceShapeKind.Ellipse => rectangle * (decimal)(Math.PI / 4),
                SpaceShapeKind.Polygon when _scale > 0 && !_shape_geometry.IsEmpty()
                    => (decimal)(_shape_geometry.GetArea() / (_scale * _scale) / 10000),
                _ => rectangle
            };
        }
    }

    public string AreaLabel => $"{AreaSquareMeters.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture)} m²";

    /// <summary>La superficie interesa en las habitaciones, no en cada caja.</summary>
    public bool HasArea => Type == SpaceType.Room && !IsNested;

    /// <summary>
    /// El nombre se muestra si entra en la figura; los sub espacios de un mueble
    /// solo lo muestran cuando se pueden elegir, para no saturar el plano.
    /// </summary>
    public bool CanShowName => Width >= 36 && Height >= 16 && (!IsNested || IsPickable);

    /// <summary>Ancho máximo de la etiqueta: se recorta con «…» si no entra.</summary>
    public double LabelMaxWidth => Math.Max(20, Width - 8);

    /// <summary>Letra más chica en espacios pequeños, para que el nombre entre.</summary>
    public double LabelFontSize => Height < 40 || Width < 70 ? 10 : 12;

    public int ItemCount
    {
        get => _item_count;
        private set => SetProperty(ref _item_count, value);
    }

    public PlanBadgeSeverity BadgeSeverity
    {
        get => _badge_severity;
        private set => SetProperty(ref _badge_severity, value);
    }

    public string BadgeToolTip
    {
        get => _badge_tool_tip;
        private set => SetProperty(ref _badge_tool_tip, value);
    }

    /// <summary>Insignia visible: hay artículos y entra en la figura.</summary>
    public bool HasBadge => ItemCount > 0 && Width >= 22 && Height >= 14 && (!IsNested || IsPickable);

    public string BadgeLabel => ItemCount > 99 ? "99+" : ItemCount.ToString(System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>Aplica la cantidad de artículos y el peor estado que hay dentro.</summary>
    public void ApplyBadge(PlanSpaceBadge badge)
    {
        ItemCount = badge.ItemCount;
        BadgeSeverity = badge.Severity;
        BadgeToolTip = badge.ToolTip;
        OnPropertyChanged(nameof(HasBadge));
        OnPropertyChanged(nameof(BadgeLabel));
    }

    /// <summary>Forma parte del camino hasta el artículo buscado (habitación, mueble, caja).</summary>
    public bool IsOnSearchPath
    {
        get => _is_on_search_path;
        set => SetProperty(ref _is_on_search_path, value);
    }

    /// <summary>Queda atenuado unos segundos para que resalte el camino buscado.</summary>
    public bool IsSearchDimmed
    {
        get => _is_search_dimmed;
        set => SetProperty(ref _is_search_dimmed, value);
    }

    public ObservableCollection<PlanGridLine> InteriorMinorGridLines { get; } = [];

    public ObservableCollection<PlanGridLine> InteriorMajorGridLines { get; } = [];

    public bool IsSelected
    {
        get => _is_selected;
        set => SetProperty(ref _is_selected, value);
    }

    public string SelectionLabel => IsSelected ? "Seleccionado" : string.Empty;

    /// <summary>Resalta el espacio mientras se arrastra un artículo encima.</summary>
    public bool IsDropTarget
    {
        get => _is_drop_target;
        set => SetProperty(ref _is_drop_target, value);
    }

    /// <summary>
    /// Resalta el espacio mientras se arrastra otro espacio que puede contenerlo.
    /// </summary>
    public bool IsReparentTarget
    {
        get => _is_reparent_target;
        set => SetProperty(ref _is_reparent_target, value);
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

    /// <summary>
    /// Indica si el espacio recibe clics. Un sub espacio dentro de un mueble
    /// solo se puede elegir (y arrastrar) después de seleccionar su mueble, así
    /// el primer clic siempre toma el mueble completo; mientras tanto se dibuja
    /// más transparente.
    /// </summary>
    public bool IsPickable
    {
        get => _is_pickable;
        set
        {
            if (SetProperty(ref _is_pickable, value))
            {
                OnPropertyChanged(nameof(CanShowName));
                OnPropertyChanged(nameof(HasBadge));
            }
        }
    }

    /// <summary>Resalta el borde válido mientras se apunta con la puerta.</summary>
    public bool IsDoorPlacementTarget
    {
        get => _is_door_placement_target;
        set => SetProperty(ref _is_door_placement_target, value);
    }

    /// <summary>
    /// Marca el interior de la habitación como zona no válida para una puerta.
    /// </summary>
    public bool IsDoorPlacementInvalid
    {
        get => _is_door_placement_invalid;
        set => SetProperty(ref _is_door_placement_invalid, value);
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
            _committed_rotation_y_degrees,
            ParentId);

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

    public void ApplyBoundaryGeometry(Geometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        BoundaryGeometry = geometry;
    }

    public void ApplyScale(double scale) =>
        ApplyScale(scale, PlanLayoutCalculator.margin, PlanLayoutCalculator.margin);

    /// <summary>
    /// Aplica la escala y el origen del lienzo. El origen crece cuando hay
    /// espacios girados para que la rotación no se recorte en los bordes.
    /// </summary>
    public void ApplyScale(double scale, double origin_x, double origin_y)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        _scale = scale;
        _origin_x = origin_x;
        _origin_y = origin_y;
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
            _scale,
            _origin_x,
            _origin_y);

        Left = rectangle.Left;
        Top = rectangle.Top;
        Width = rectangle.Width;
        Height = rectangle.Height;
        var shape_geometry = PlanShapeGeometryBuilder.Build(
            ShapeKind,
            ShapePoints,
            rectangle.Width,
            rectangle.Height);
        BoundaryGeometry = shape_geometry;
        ShapeGeometry = shape_geometry;
        RebuildOpenings();
        var grid = PlanGridBuilder.BuildLocal(
            Math.Max(1, rectangle.Width),
            Math.Max(1, rectangle.Height),
            _scale);
        InteriorMinorGridLines.Clear();
        foreach (var line in grid.MinorLines)
        {
            InteriorMinorGridLines.Add(line);
        }

        InteriorMajorGridLines.Clear();
        foreach (var line in grid.MajorLines)
        {
            InteriorMajorGridLines.Add(line);
        }
        ShowDetails = rectangle.Width >= minimum_detailed_width
            && rectangle.Height >= minimum_detailed_height;
        OnPropertyChanged(nameof(AreaLabel));
        OnPropertyChanged(nameof(CanShowName));
        OnPropertyChanged(nameof(LabelMaxWidth));
        OnPropertyChanged(nameof(LabelFontSize));
        OnPropertyChanged(nameof(HasBadge));
    }

    private void RebuildOpenings()
    {
        WallLines.Clear();
        Doors.Clear();
        if (_walls.Count == 0)
        {
            return;
        }

        var geometry = PlanOpeningsBuilder.Build(
            _walls,
            _scale,
            origin_x: 0,
            origin_y: 0,
            wall_color: Color);
        foreach (var wall in geometry.Walls)
        {
            WallLines.Add(wall);
        }

        foreach (var door in geometry.Doors)
        {
            Doors.Add(door);
        }
    }

    private static decimal NormalizeRotation(decimal rotation_y_degrees)
    {
        var normalized = rotation_y_degrees % 360m;
        return normalized < 0 ? normalized + 360m : normalized;
    }
}
