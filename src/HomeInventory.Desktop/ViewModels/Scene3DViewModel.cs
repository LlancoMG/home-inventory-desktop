using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Presentation;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>
/// Vista 3D de un nivel de espacios: piso del espacio actual, cajas de los
/// hijos directos y descendientes atenuados, marcadores de artículos, encuadre
/// de cámara, selección y resaltado del resultado de búsqueda. La lógica de
/// geometría vive en <see cref="Scene3DSceneBuilder"/>,
/// <see cref="Scene3DItemMarkerPlanner"/> y <see cref="Scene3DCameraPlanner"/>
/// para poder probarla sin ventana.
/// </summary>
public sealed class Scene3DViewModel : ObservableObject
{
    private readonly Guid? _highlighted_id;
    private readonly IReadOnlyDictionary<Guid, int> _item_counts;
    private Scene3DCameraView _camera;
    private Guid? _selected_id;
    private bool _show_item_markers = true;

    public Scene3DViewModel(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        Guid? highlight_space_id = null,
        IReadOnlyDictionary<Guid, int>? item_counts = null)
    {
        Boxes = Scene3DSceneBuilder.Build(layout, viewed_space_id);
        WallDetails = Scene3DWallPlanner.BuildForSceneDetailed(layout, viewed_space_id);
        Walls = WallDetails.Select(wall => wall.Box).ToList();
        _camera = PlanOverview();
        _highlighted_id = highlight_space_id is Guid candidate
            && Boxes.Any(box => box.Id == candidate && !box.IsFloor)
                ? candidate
                : null;
        _item_counts = BuildItemCounts(item_counts, viewed_space_id);
        Markers = Scene3DItemMarkerPlanner.Build(Boxes, _item_counts);
    }

    public IReadOnlyList<Scene3DBox> Boxes { get; }

    /// <summary>
    /// Paredes y puertas guardadas de las habitaciones del nivel, incluidas
    /// las hijas. No son seleccionables.
    /// </summary>
    public IReadOnlyList<Scene3DBox> Walls { get; }

    /// <summary>
    /// Paredes y puertas con la normal exterior que usa la vista para ocultar
    /// las que quedan delante de la cámara.
    /// </summary>
    public IReadOnlyList<Scene3DWallBox> WallDetails { get; }

    public IReadOnlyList<Scene3DItemMarker> Markers { get; }

    public bool HasItemMarkers => Markers.Count > 0;

    public bool ShowItemMarkers
    {
        get => _show_item_markers;
        set => SetProperty(ref _show_item_markers, value);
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
        }
    }

    public Scene3DBox? SelectedBox =>
        SelectedId is { } id ? Boxes.FirstOrDefault(box => box.Id == id) : null;

    public bool HasSelection => SelectedBox is not null;

    public string SelectionText => SelectedBox is { } box
        ? $"{box.Name} · {box.Width:0} × {box.Height:0} × {box.Depth:0} cm"
            + (box.Opacity < 1 ? " · atenuado" : string.Empty)
            + ItemCountSuffix(box.Id)
        : "Haz clic en una caja para seleccionarla.";

    /// <summary>Cantidad real de artículos del espacio, aunque se dibujen menos.</summary>
    public int ItemCountFor(Guid space_id) =>
        _item_counts.TryGetValue(space_id, out var count) ? count : 0;

    public void Select(Guid? id)
    {
        SelectedId = id is { } candidate
            && Boxes.Any(box => box.Id == candidate && !box.IsFloor)
                ? candidate
                : null;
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
            // El piso se dibuja con Guid.Empty; sus marcadores representan los
            // artículos guardados directamente en el espacio visto.
            counts[Guid.Empty] = viewed_count;
        }

        return counts;
    }
}
