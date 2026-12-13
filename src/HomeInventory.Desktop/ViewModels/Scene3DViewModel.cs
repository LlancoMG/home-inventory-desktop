using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Presentation;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>
/// Vista 3D de un nivel de espacios: piso del espacio actual, cajas opacas de
/// hijos y descendientes, encuadre de cámara, selección y resaltado del
/// resultado de búsqueda. La lógica de geometría vive en
/// <see cref="Scene3DSceneBuilder"/> y <see cref="Scene3DCameraPlanner"/> para
/// poder probarla sin ventana.
/// </summary>
public sealed class Scene3DViewModel : ObservableObject
{
    private readonly Guid? _highlighted_id;
    private readonly IReadOnlyList<SpaceLayoutItemDto> _layout;
    private readonly Guid _viewed_space_id;
    private readonly IReadOnlyDictionary<Guid, int> _item_counts;
    private Scene3DCameraView _camera;
    private Guid? _selected_id;
    private Scene3DBox? _editor_box;
    private Scene3DBox? _committed_editor_box;
    private bool _maintain_proportions = true;
    private bool _is_position_locked;

    public Scene3DViewModel(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        Guid? highlight_space_id = null,
        IReadOnlyDictionary<Guid, int>? item_counts = null,
        double wall_height_factor = 1)
    {
        _layout = layout;
        _viewed_space_id = viewed_space_id;
        Boxes = Scene3DSceneBuilder.Build(layout, viewed_space_id);
        ApplyWallHeight(wall_height_factor);
        _camera = PlanOverview();
        _highlighted_id = highlight_space_id is Guid candidate
            && Boxes.Any(box => box.Id == candidate && !box.IsFloor)
                ? candidate
                : null;
        _item_counts = BuildItemCounts(item_counts, viewed_space_id);
    }

    public IReadOnlyList<Scene3DBox> Boxes { get; }

    /// <summary>
    /// Paredes y puertas guardadas de las habitaciones del nivel, incluidas
    /// las hijas. No son seleccionables.
    /// </summary>
    public IReadOnlyList<Scene3DBox> Walls { get; private set; } = [];

    /// <summary>
    /// Paredes y puertas con la normal exterior que usa la vista para ocultar
    /// las que quedan delante de la cámara.
    /// </summary>
    public IReadOnlyList<Scene3DWallBox> WallDetails { get; private set; } = [];

    /// <summary>Fracción de la altura real con que se dibujan las paredes (1, media o baja).</summary>
    public double WallHeightFactor { get; private set; } = 1;

    /// <summary>
    /// Recalcula las paredes con otra altura (vista «casa de muñecas», T-12.12)
    /// sin tocar las cajas ni la cámara: solo se rehace el visual de paredes.
    /// </summary>
    public void ApplyWallHeight(double factor)
    {
        WallHeightFactor = Math.Clamp(factor, 0.1, 1);
        WallDetails = Scene3DWallPlanner.BuildForSceneDetailed(_layout, _viewed_space_id, WallHeightFactor);
        Walls = WallDetails
            .Where(wall => !wall.IsOpening)
            .Select(wall => wall.Box)
            .ToList();
    }

    public Scene3DCameraView Camera
    {
        get => _camera;
        private set => SetProperty(ref _camera, value);
    }

    public Guid? HighlightedId => _highlighted_id;

    public Scene3DBox? HighlightedBox =>
        _highlighted_id is Guid id ? Boxes.FirstOrDefault(box => box.Id == id) : null;

    public bool HasHighlight => HighlightedBox is not null;

    public string HighlightText => HighlightedBox is { } box
        ? $"Resultado de búsqueda: {box.Name}"
        : string.Empty;

    public Guid? SelectedId
    {
        get => _selected_id;
        private set
        {
            if (!SetProperty(ref _selected_id, value))
            {
                return;
            }

            OnPropertyChanged(nameof(SelectedBox));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(SelectionText));
            OnPropertyChanged(nameof(IsEditorVisible));
            OnPropertyChanged(nameof(CanMoveSelected));
            OnPropertyChanged(nameof(EditorWidthMillimeters));
            OnPropertyChanged(nameof(EditorDepthMillimeters));
            OnPropertyChanged(nameof(EditorHeightMillimeters));
            OnPropertyChanged(nameof(EditorDistanceFromFloorMillimeters));
            OnPropertyChanged(nameof(EditorRotationYDegrees));
            OnPropertyChanged(nameof(HasPendingEditorTransform));
        }
    }

    public Scene3DBox? SelectedBox =>
        SelectedId is { } id
            ? _editor_box is { } edited && edited.Id == id
                ? edited
                : Boxes.FirstOrDefault(box => box.Id == id)
            : null;

    public bool HasSelection => SelectedBox is not null;

    public bool IsEditorVisible => SelectedBox is { IsFloor: false, IsRoom: false };

    public bool CanMoveSelected => IsEditorVisible && !_is_position_locked;

    public bool HasPendingEditorTransform =>
        _editor_box is not null && _editor_box != _committed_editor_box;

    public bool MaintainProportions
    {
        get => _maintain_proportions;
        set => SetProperty(ref _maintain_proportions, value);
    }

    public bool IsPositionLocked
    {
        get => _is_position_locked;
        set
        {
            if (SetProperty(ref _is_position_locked, value))
            {
                OnPropertyChanged(nameof(CanMoveSelected));
            }
        }
    }

    public double EditorWidthMillimeters
    {
        get => (SelectedBox?.Width ?? 0) * 10;
        set => ResizeSelected(width: value / 10);
    }

    public double EditorDepthMillimeters
    {
        get => (SelectedBox?.Depth ?? 0) * 10;
        set => ResizeSelected(depth: value / 10);
    }

    public double EditorHeightMillimeters
    {
        get => (SelectedBox?.Height ?? 0) * 10;
        set => ResizeSelected(height: value / 10);
    }

    public double EditorDistanceFromFloorMillimeters
    {
        get => SelectedBox is { } box ? Math.Max(0, box.CenterY - (box.Height / 2)) * 10 : 0;
        set
        {
            if (IsPositionLocked || SelectedBox is not { } box || !double.IsFinite(value))
            {
                return;
            }

            var floor_distance = Math.Max(0, value / 10);
            SetEditorBox(box with { CenterY = floor_distance + (box.Height / 2) });
        }
    }

    public double EditorRotationYDegrees
    {
        get => SelectedBox?.RotationYDegrees ?? 0;
        set
        {
            if (SelectedBox is not { } box || !double.IsFinite(value))
            {
                return;
            }

            var normalized = ((value % 360) + 360) % 360;
            SetEditorBox(box with { RotationYDegrees = normalized });
        }
    }

    public event EventHandler? EditorTransformCommitRequested;

    public string SelectionText => SelectedBox is { } box
        ? $"{box.Name} · {box.Width:0} × {box.Height:0} × {box.Depth:0} cm"
            + ItemCountSuffix(box.Id)
        : "Haz clic en una caja para seleccionarla.";

    /// <summary>Cantidad real de artículos del espacio, aunque se dibujen menos.</summary>
    public int ItemCountFor(Guid space_id) =>
        _item_counts.TryGetValue(space_id, out var count) ? count : 0;

    public void Select(Guid? id)
    {
        Guid? selected_id = id is { } candidate
            && Boxes.Any(box => box.Id == candidate && !box.IsFloor)
                ? candidate
                : null;
        if (selected_id != SelectedId)
        {
            _editor_box = null;
            _committed_editor_box = null;
        }

        SelectedId = selected_id;
    }

    public void CommitEditorTransform() => EditorTransformCommitRequested?.Invoke(this, EventArgs.Empty);

    public void MarkEditorTransformCommitted()
    {
        _committed_editor_box = _editor_box;
        OnPropertyChanged(nameof(HasPendingEditorTransform));
    }

    public void RevertEditorTransform()
    {
        _editor_box = null;
        _committed_editor_box = null;
        RaiseEditorPropertiesChanged();
    }

    /// <summary>
    /// Mueve la cámara al encuadre de una caja. Un id desconocido, el piso o
    /// null vuelven al encuadre general.
    /// </summary>
    public void FocusOn(Guid? id)
    {
        Camera = id is Guid candidate
            && Boxes.FirstOrDefault(box => box.Id == candidate && !box.IsFloor) is { } box
                ? Scene3DCameraPlanner.PlanFor(box)
                : PlanOverview();
    }

    public void ResetCamera() => Camera = PlanOverview();

    /// <summary>
    /// Encuadre general que incluye el piso, los muebles y las paredes. Así una
    /// habitación pequeña con paredes altas no queda recortada por arriba y el
    /// conjunto aparece centrado, con las paredes del fondo a la vista.
    /// </summary>
    private Scene3DCameraView PlanOverview() =>
        Scene3DCameraPlanner.Plan(
            Walls.Count == 0 ? Boxes : [.. Boxes, .. Walls]);

    /// <summary>
    /// Guarda la cámara que dejó la órbita del mouse para que el teclado siga
    /// moviendo desde esa posición y no desde el último encuadre calculado.
    /// </summary>
    public void SetCamera(Scene3DCameraView view) => Camera = view;

    /// <summary>Desplaza la cámara con el teclado conservando el ángulo de visión.</summary>
    public void MoveCamera(Scene3DMoveDirection direction, double distance_centimeters) =>
        Camera = Scene3DCameraNavigator.Move(Camera, direction, distance_centimeters);

    /// <summary>Gira la cámara alrededor del objetivo con Q/E.</summary>
    public void OrbitCamera(double angle_degrees) =>
        Camera = Scene3DCameraNavigator.Orbit(Camera, angle_degrees);

    private string ItemCountSuffix(Guid space_id)
    {
        var count = ItemCountFor(space_id);
        return count > 0 ? $" · {count} artículo(s)" : string.Empty;
    }

    private void ResizeSelected(double? width = null, double? height = null, double? depth = null)
    {
        if (SelectedBox is not { } box
            || (width is double width_value && !double.IsFinite(width_value))
            || (height is double height_value && !double.IsFinite(height_value))
            || (depth is double depth_value && !double.IsFinite(depth_value)))
        {
            return;
        }

        var requested = width ?? height ?? depth;
        var original = width is not null ? box.Width
            : height is not null ? box.Height
            : box.Depth;
        var value = Math.Max(
            Scene3DSceneBuilder.minimum_side_centimeters,
            requested ?? original);
        var factor = original > 0 ? value / original : 1;
        if (MaintainProportions)
        {
            factor = Math.Max(
                factor,
                Math.Max(
                    Scene3DSceneBuilder.minimum_side_centimeters / box.Width,
                    Math.Max(
                        Scene3DSceneBuilder.minimum_side_centimeters / box.Height,
                        Scene3DSceneBuilder.minimum_side_centimeters / box.Depth)));
        }

        var new_height = height is not null || MaintainProportions
            ? box.Height * factor
            : box.Height;
        var distance_from_floor = box.CenterY - (box.Height / 2);
        var updated = box with
        {
            Width = width is not null || MaintainProportions ? box.Width * factor : box.Width,
            Height = new_height,
            Depth = depth is not null || MaintainProportions ? box.Depth * factor : box.Depth,
            CenterY = distance_from_floor + (new_height / 2)
        };
        SetEditorBox(updated);
    }

    private void SetEditorBox(Scene3DBox box)
    {
        _editor_box = box;
        RaiseEditorPropertiesChanged();
    }

    private void RaiseEditorPropertiesChanged()
    {
        OnPropertyChanged(nameof(SelectedBox));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(EditorWidthMillimeters));
        OnPropertyChanged(nameof(EditorDepthMillimeters));
        OnPropertyChanged(nameof(EditorHeightMillimeters));
        OnPropertyChanged(nameof(EditorDistanceFromFloorMillimeters));
        OnPropertyChanged(nameof(EditorRotationYDegrees));
        OnPropertyChanged(nameof(HasPendingEditorTransform));
    }

    /// <summary>
    /// Normaliza los conteos y asigna al piso del nivel los artículos que están
    /// directamente en el espacio visto.
    /// </summary>
    private static IReadOnlyDictionary<Guid, int> BuildItemCounts(
        IReadOnlyDictionary<Guid, int>? item_counts,
        Guid viewed_space_id)
    {
        if (item_counts is null || item_counts.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        var counts = item_counts
            .Where(pair => pair.Value > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        if (counts.TryGetValue(viewed_space_id, out var viewed_count))
        {
            // El piso se dibuja con Guid.Empty; su conteo representa los
            // artículos guardados directamente en el espacio visto.
            counts[Guid.Empty] = viewed_count;
        }

        return counts;
    }
}
