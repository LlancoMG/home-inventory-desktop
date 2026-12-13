using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using HelixToolkit.Wpf;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Escena 3D reutilizable: dibuja el piso, los hijos directos y los
/// descendientes con HelixToolkit.Wpf, encuadra la cámara, permite mover cajas
/// con el mouse y la flecha vertical, y navega con el teclado. El tamaño y la
/// rotación se editan en el panel lateral. Se usa dentro de
/// <see cref="Scene3DWindow"/> y en el área central de <c>MainWindow</c>.
/// </summary>
public partial class Scene3DView : UserControl
{
    private const double click_drag_threshold_pixels = 8;
    private const double resize_handle_size_pixels = 6;
    private const double minimum_resize_handle_centimeters = 0.6;
    private const double maximum_resize_handle_centimeters = 4;

    // Fracción del asa que se mete dentro del mueble: así apenas sobresale
    // del vértice y no tapa la vista.
    private const double resize_handle_inset_factor = 0.35;
    private const double resize_probe_centimeters = 10;

    private readonly List<Scene3DVisual> _visuals = [];
    private readonly List<WallVisual> _wall_visuals = [];
    private readonly List<Scene3DWallBox> _opening_markers = [];
    private readonly List<RoomFaceVisual> _room_faces = [];
    private readonly Dictionary<Visual3D, Scene3DBox> _boxes_by_visual = [];
    private readonly Dictionary<Visual3D, Scene3DBox> _move_handles_by_visual = [];
    private readonly Scene3DCameraMotion _camera_motion = new();
    private readonly Stopwatch _camera_clock = new();
    private readonly DispatcherTimer _camera_timer;
    private Scene3DViewModel? _view_model;
    private ModelVisual3D? _wall_visual;
    private ModelVisual3D? _shadow_visual;
    private double _wall_height_factor = 1;
    private ModelVisual3D? _move_handle_visual;
    private Guid? _loaded_viewed_space_id;
    private Guid? _loaded_highlight_space_id;
    private Guid? _applied_selected_id;
    private Guid? _applied_highlighted_id;
    private Point _mouse_down_position;
    private Point3D _drag_start_intersection;
    private Point3D _drag_plane_origin;
    private Vector3D _drag_plane_normal;
    private Scene3DBox? _drag_start_box;
    private Scene3DBox? _preview_box;
    private Scene3DDragMode _drag_mode;
    private bool _is_transform_dragging;
    private bool _drag_vertical;
    private bool _pending_highlight_flight;
    private bool _suppress_camera_apply;
    private bool _is_applying_camera;
    private readonly Dictionary<Guid, Scene3DBox> _boxes_by_id = [];
    private readonly Dictionary<GeometryModel3D, Scene3DResizeGrip> _resize_handles_by_model = [];
    private readonly Dictionary<Scene3DAxis, (double X, double Y)> _resize_screen_axes = [];
    private ModelVisual3D? _resize_handle_visual;
    private Scene3DResizeGrip? _active_resize_handle;
    private Scene3DAxis? _resize_axis;
    private Point _right_button_down_position;

    public Scene3DView()
    {
        InitializeComponent();

        // El mouse queda reservado para editar espacios; la cámara se navega
        // con WASD/QE y el zoom sigue disponible con la rueda.
        Viewport.RotateGesture = new MouseGesture(MouseAction.None);
        Viewport.RotateGesture2 = new MouseGesture(MouseAction.None);
        Viewport.PanGesture = new MouseGesture(MouseAction.None);
        Viewport.PanGesture2 = new MouseGesture(MouseAction.None);
        Viewport.CameraChanged += OnViewportCameraChanged;
        Viewport.MouseMove += OnViewportMouseMove;
        Viewport.PreviewMouseRightButtonDown += OnViewportPreviewMouseRightButtonDown;

        // La ayuda inferior se muestra al entrar y se quita en cuanto se usa el
        // plano, para dejarle todo el alto al visor.
        Viewport.PreviewMouseDown += (_, _) => HideHelpText();
        Viewport.PreviewMouseWheel += (_, _) => HideHelpText();
        Viewport.AddHandler(
            MouseRightButtonUpEvent,
            new MouseButtonEventHandler(OnViewportMouseRightButtonUp),
            handledEventsToo: true);

        // El clic final llega también cuando el arrastre marcó el evento como
        // gestionado para editar una caja.
        Viewport.AddHandler(
            MouseLeftButtonUpEvent,
            new MouseButtonEventHandler(OnViewportMouseLeftButtonUp),
            handledEventsToo: true);

        // El movimiento continuo se calcula por tiempo, no por el autorepeat
        // del sistema; así arranca y frena suave y no da saltos.
        _camera_timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _camera_timer.Tick += OnCameraTick;
        Loaded += OnViewLoaded;
        Unloaded += OnViewUnloaded;
    }

    /// <summary>
    /// Se dispara cuando el usuario selecciona una caja en la escena. El valor
    /// es el id del espacio o <c>null</c> si hizo clic en el vacío o en el piso.
    /// </summary>
    public event Action<Guid?>? SpaceSelected;

    /// <summary>Guarda la transformación aplicada al espacio desde el editor 3D.</summary>
    public event Func<Scene3DSpaceTransform, Task<bool>>? SpaceTransformCommitted;

    /// <summary>
    /// Se dispara al elegir una opción del menú contextual de un mueble: agregar
    /// artículo, crear sub espacio, editar, duplicar o eliminar.
    /// </summary>
    public event Action<Scene3DSpaceAction, Guid>? SpaceActionRequested;

    /// <summary>
    /// Carga o reemplaza la escena con el diseño completo del nivel. El
    /// resaltado de búsqueda se ignora si no pertenece a la escena o es el piso.
    /// </summary>
    public void Load(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        Guid? highlight_space_id = null,
        IReadOnlyDictionary<Guid, int>? item_counts = null,
        Guid? selected_space_id = null)
    {
        var maintain_proportions = _view_model?.MaintainProportions ?? true;
        var is_position_locked = _view_model?.IsPositionLocked ?? false;
        var previous_camera = _view_model is not null
            && _loaded_viewed_space_id == viewed_space_id
            && _loaded_highlight_space_id == highlight_space_id
            && Viewport.Camera is ProjectionCamera current_camera
                ? new Scene3DCameraView(
                    current_camera.Position,
                    current_camera.Position + current_camera.LookDirection,
                    current_camera.UpDirection)
                : null;
        EndTransformDrag();
        _preview_box = null;
        if (_view_model is not null)
        {
            _view_model.PropertyChanged -= OnViewModelPropertyChanged;
            _view_model.EditorTransformCommitRequested -= OnEditorTransformCommitRequested;
        }

        _view_model = new Scene3DViewModel(
            layout,
            viewed_space_id,
            highlight_space_id,
            item_counts,
            _wall_height_factor);
        _view_model.MaintainProportions = maintain_proportions;
        _view_model.IsPositionLocked = is_position_locked;
        _view_model.Select(selected_space_id);
        DataContext = _view_model;
        _view_model.PropertyChanged += OnViewModelPropertyChanged;
        _view_model.EditorTransformCommitRequested += OnEditorTransformCommitRequested;
        BuildScene();

        _loaded_viewed_space_id = viewed_space_id;
        _loaded_highlight_space_id = highlight_space_id;
        if (previous_camera is not null)
        {
            _view_model.SetCamera(previous_camera);
            ApplyCamera();
        }
        else
        {
            _pending_highlight_flight = _view_model.HasHighlight;
            FlyToHighlight();
        }

        FocusView();
    }

    /// <summary>Selecciona una caja sin disparar <see cref="SpaceSelected"/>.</summary>
    public void SelectSpace(Guid? space_id) => _view_model?.Select(space_id);

    /// <summary>Devuelve la cámara al encuadre inicial de todas las cajas.</summary>
    public void ResetView()
    {
        _view_model?.ResetCamera();
        ApplyCamera();
    }

    /// <summary>Vuela hasta la caja seleccionada, si hay una.</summary>
    public void FlyToSelection()
    {
        if (_view_model?.SelectedBox is { } box)
        {
            FlyToBox(box);
        }
    }

    private void BuildScene()
    {
        if (_shadow_visual is not null)
        {
            Viewport.Children.Remove(_shadow_visual);
            _shadow_visual = null;
        }

        foreach (var item in _visuals)
        {
            Viewport.Children.Remove(item.Visual);
        }

        _visuals.Clear();
        _room_faces.Clear();
        _boxes_by_visual.Clear();
        _boxes_by_id.Clear();
        _applied_selected_id = null;
        _applied_highlighted_id = null;
        RemoveVerticalMoveHandle();
        RemoveResizeHandles();

        if (_view_model is null)
        {
            return;
        }

        foreach (var box in _view_model.Boxes)
        {
            _boxes_by_id[box.Id] = box;
        }

        foreach (var item in Scene3DVisualBuilder.Build(_view_model.Boxes))
        {
            _visuals.Add(item);
            foreach (var face in item.Faces)
            {
                _room_faces.Add(new RoomFaceVisual(
                    item.Box.Id,
                    item.Box.IsRoom,
                    face,
                    face.Model.Material));
            }

            if (!item.Box.IsFloor)
            {
                // El piso no es seleccionable: al hacer clic en él se limpia la
                // selección en vez de marcar el espacio actual.
                _boxes_by_visual[item.Visual] = item.Box;
            }

            Viewport.Children.Add(item.Visual);
        }

        BuildContactShadows();
        UpdateMaterials();
        BuildWalls();
        ApplyCamera();
        BuildVerticalMoveHandle();
        MoveTranslucentVisualsToEnd();
    }

    /// <summary>
    /// Pasa los contenedores translúcidos al final del árbol visual, de adentro
    /// hacia afuera, para que los muebles y paredes que contienen
    /// se dibujen antes y no parpadeen detrás del vidrio.
    /// </summary>
    private void MoveTranslucentVisualsToEnd()
    {
        foreach (var item in Scene3DVisualBuilder.OrderTranslucentForDrawing(_visuals, item => item.Box))
        {
            if (Viewport.Children.Remove(item.Visual))
            {
                Viewport.Children.Add(item.Visual);
            }
        }
    }

    /// <summary>
    /// Reconstruye las paredes y puertas guardadas como un solo visual
    /// agrupado: no son seleccionables ni participan de la selección
    /// compartida. Cada tramo conserva su material para poder ocultarlo y
    /// mostrarlo sin reconstruir la escena.
    /// </summary>
    private void BuildWalls()
    {
        if (_wall_visual is not null)
        {
            Viewport.Children.Remove(_wall_visual);
            _wall_visual = null;
        }

        _wall_visuals.Clear();
        _opening_markers.Clear();

        if (_view_model is null || _view_model.WallDetails.Count == 0)
        {
            return;
        }

        var group = new Model3DGroup();
        foreach (var wall in _view_model.WallDetails)
        {
            if (wall.IsOpening)
            {
                _opening_markers.Add(wall);
                continue;
            }

            var visual = new WallVisual(wall);
            _wall_visuals.Add(visual);
            group.Children.Add(visual.Visual.Model);
            if (visual.Cutaway is not null)
            {
                group.Children.Add(visual.Cutaway);
            }
        }

        _wall_visual = new ModelVisual3D { Content = group };
        Viewport.Children.Add(_wall_visual);
        UpdateWallVisibility();
    }

    /// <summary>
    /// Aplica el corte de paredes: se recortan a un zócalo las que la cámara
    /// mira desde afuera y las que quedan entre la cámara y el punto enfocado;
    /// las del fondo quedan enteras para marcar dónde termina cada habitación.
    /// Puertas, dinteles y aberturas siguen a su pared. El piso nunca se toca.
    /// </summary>
    private void UpdateWallVisibility()
    {
        if (_wall_visuals.Count == 0)
        {
            return;
        }

        var camera = Viewport.Camera as ProjectionCamera;
        var focus = camera is null ? default : GetCameraFocus(camera);
        foreach (var wall in _wall_visuals)
        {
            var hide = camera is not null
                && Scene3DWallCulling.ShouldHide(
                    wall.Wall,
                    camera.Position.X,
                    camera.Position.Z,
                    focus.X,
                    focus.Z);
            if (wall.IsHidden == hide)
            {
                continue;
            }

            wall.IsHidden = hide;
            Material? material = hide ? null : wall.VisibleMaterial;
            wall.Visual.Model.Material = material;
            wall.Visual.Model.BackMaterial = material;
            if (wall.Cutaway is not null)
            {
                Material? cutaway_material = hide ? wall.VisibleMaterial : null;
                wall.Cutaway.Material = cutaway_material;
                wall.Cutaway.BackMaterial = cutaway_material;
            }
        }
    }

    private static (double X, double Z) GetCameraFocus(ProjectionCamera camera) =>
        Scene3DWallCulling.FindFocus(
            camera.Position.X,
            camera.Position.Y,
            camera.Position.Z,
            camera.LookDirection.X,
            camera.LookDirection.Y,
            camera.LookDirection.Z);

    private void OnViewportCameraChanged(object? sender, RoutedEventArgs e)
    {
        // Al aplicar un encuadre se asignan posición, dirección y vector arriba;
        // cada asignación dispara este evento con la cámara a medio actualizar.
        // Se evita recalcular el corte tres veces y se hace una sola vez al final.
        if (_is_applying_camera)
        {
            return;
        }

        UpdateWallVisibility();
        UpdateRoomVisibility();

        // Las asas siguen a la cara que mira la cámara y mantienen su tamaño
        // en pantalla al acercar o alejar.
        if (_resize_handle_visual is not null && _drag_mode != Scene3DDragMode.Resize)
        {
            BuildResizeHandles();
        }
    }

    /// <summary>
    /// Reconstruye los manipuladores del mueble seleccionado: la flecha para
    /// subir o bajar y las asas de redimensión de la cara visible.
    /// </summary>
    private void BuildVerticalMoveHandle()
    {
        BuildMoveArrow();
        BuildResizeHandles();
    }

    private void BuildMoveArrow()
    {
        RemoveVerticalMoveHandle();
        var box = _preview_box ?? _view_model?.SelectedBox;
        if (box is null || box.IsFloor || box.IsRoom || _view_model?.CanMoveSelected != true)
        {
            return;
        }

        var handle_size = Math.Clamp(
            Math.Min(box.Width, box.Depth) * 0.08,
            5,
            12);
        var shaft_height = handle_size * 1.8;
        var head_height = handle_size * 0.7;
        var top_y = box.CenterY + (box.Height / 2);
        var material = Scene3DVisualBuilder.CreateMaterial("#4F8CFF", is_selected: true);
        var shaft_box = new Scene3DBox(
            Guid.Empty,
            string.Empty,
            box.CenterX,
            top_y + (shaft_height / 2),
            box.CenterZ,
            handle_size * 0.18,
            shaft_height,
            handle_size * 0.18,
            0,
            "#4F8CFF");
        var group = new Model3DGroup();
        var shaft = new GeometryModel3D(
            Scene3DVisualBuilder.CreateBoxMesh(shaft_box),
            material)
        {
            BackMaterial = material
        };
        group.Children.Add(shaft);

        var head = CreateArrowHead(
            box.CenterX,
            top_y + shaft_height,
            box.CenterZ,
            handle_size * 0.8,
            head_height,
            material);
        group.Children.Add(head);

        _move_handle_visual = new ModelVisual3D { Content = group };
        _move_handles_by_visual[_move_handle_visual] = box;
        Viewport.Children.Add(_move_handle_visual);
    }

    private static GeometryModel3D CreateArrowHead(
        double center_x,
        double base_y,
        double center_z,
        double width,
        double height,
        Material material)
    {
        var half = width / 2;
        var base_points = new[]
        {
            new Point3D(center_x - half, base_y, center_z - half),
            new Point3D(center_x + half, base_y, center_z - half),
            new Point3D(center_x + half, base_y, center_z + half),
            new Point3D(center_x - half, base_y, center_z + half)
        };
        var apex = new Point3D(center_x, base_y + height, center_z);
        var positions = new Point3DCollection();
        var normals = new Vector3DCollection();
        var indices = new Int32Collection();
        for (var index = 0; index < base_points.Length; index++)
        {
            AddTriangle(
                base_points[index],
                base_points[(index + 1) % base_points.Length],
                apex,
                positions,
                normals,
                indices);
        }

        AddTriangle(base_points[0], base_points[2], base_points[1], positions, normals, indices);
        AddTriangle(base_points[0], base_points[3], base_points[2], positions, normals, indices);
        var mesh = new MeshGeometry3D
        {
            Positions = positions,
            Normals = normals,
            TriangleIndices = indices
        };
        mesh.Freeze();
        return new GeometryModel3D(mesh, material) { BackMaterial = material };
    }

    private static void AddTriangle(
        Point3D first,
        Point3D second,
        Point3D third,
        Point3DCollection positions,
        Vector3DCollection normals,
        Int32Collection indices)
    {
        var normal = Vector3D.CrossProduct(second - first, third - first);
        normal.Normalize();
        var index = positions.Count;
        positions.Add(first);
        positions.Add(second);
        positions.Add(third);
        normals.Add(normal);
        normals.Add(normal);
        normals.Add(normal);
        indices.Add(index);
        indices.Add(index + 1);
        indices.Add(index + 2);
    }

    private void RemoveVerticalMoveHandle()
    {
        if (_move_handle_visual is not null)
        {
            Viewport.Children.Remove(_move_handle_visual);
            _move_handle_visual = null;
        }

        _move_handles_by_visual.Clear();
    }

    /// <summary>
    /// Dibuja cuatro cubos pequeños en los vértices de la cara del mueble que
    /// mira la cámara. Su tamaño se calcula para verse siempre de unos pocos
    /// píxeles y no tapar el mueble.
    /// </summary>
    private void BuildResizeHandles()
    {
        RemoveResizeHandles();
        var box = _preview_box ?? _view_model?.SelectedBox;
        if (box is null
            || box.IsFloor
            || box.IsRoom
            || _view_model?.IsEditorVisible != true
            || Viewport.Camera is not PerspectiveCamera camera)
        {
            return;
        }

        var handles = _drag_mode == Scene3DDragMode.Resize && _active_resize_handle is { } active
            ? [WithPosition(active, box)]
            : Scene3DResizeCalculator.PlanHandles(
                box,
                camera.Position.X,
                camera.Position.Y,
                camera.Position.Z);
        var material = Scene3DVisualBuilder.CreateMaterial("#FFFFFF", is_selected: true);
        var group = new Model3DGroup();
        foreach (var handle in handles)
        {
            var size = HandleSizeAt(camera, new Point3D(handle.PositionX, handle.PositionY, handle.PositionZ));
            var inset = size * resize_handle_inset_factor;
            var inner_box = box with
            {
                Width = Math.Max(box.Width - (2 * inset), 0.1),
                Height = Math.Max(box.Height - (2 * inset), 0.1),
                Depth = Math.Max(box.Depth - (2 * inset), 0.1)
            };
            var (cube_x, cube_y, cube_z) = Scene3DResizeCalculator.CornerPosition(
                inner_box,
                handle.SignX,
                handle.SignY,
                handle.SignZ);
            var cube = new Scene3DBox(
                Guid.Empty,
                string.Empty,
                cube_x,
                cube_y,
                cube_z,
                size,
                size,
                size,
                box.RotationYDegrees,
                "#FFFFFF");
            var model = new GeometryModel3D(Scene3DVisualBuilder.CreateBoxMesh(cube), material)
            {
                BackMaterial = material,
                Transform = new RotateTransform3D(
                    new AxisAngleRotation3D(new Vector3D(0, 1, 0), box.RotationYDegrees),
                    new Point3D(cube.CenterX, cube.CenterY, cube.CenterZ))
            };
            _resize_handles_by_model[model] = handle;
            group.Children.Add(model);
        }

        _resize_handle_visual = new ModelVisual3D { Content = group };
        Viewport.Children.Add(_resize_handle_visual);
    }

    private static Scene3DResizeGrip WithPosition(Scene3DResizeGrip handle, Scene3DBox box)
    {
        var (x, y, z) = Scene3DResizeCalculator.CornerPosition(box, handle.SignX, handle.SignY, handle.SignZ);
        return handle with { PositionX = x, PositionY = y, PositionZ = z };
    }

    private double HandleSizeAt(PerspectiveCamera camera, Point3D point)
    {
        var height = Viewport.ActualHeight > 0 ? Viewport.ActualHeight : 600;
        var distance = (camera.Position - point).Length;
        var centimeters_per_pixel = 2 * distance * Math.Tan(camera.FieldOfView * Math.PI / 360) / height;
        return Math.Clamp(
            centimeters_per_pixel * resize_handle_size_pixels,
            minimum_resize_handle_centimeters,
            maximum_resize_handle_centimeters);
    }

    private void RemoveResizeHandles()
    {
        if (_resize_handle_visual is not null)
        {
            Viewport.Children.Remove(_resize_handle_visual);
            _resize_handle_visual = null;
        }

        _resize_handles_by_model.Clear();
    }

    private void OnViewLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnViewLoaded;
        if (Window.GetWindow(this) is { } window)
        {
            window.Deactivated += OnHostDeactivated;
        }

        FlyToHighlight();
        FocusView();
    }

    private void OnViewUnloaded(object sender, RoutedEventArgs e)
    {
        StopCameraMotion();
        if (Window.GetWindow(this) is { } window)
        {
            window.Deactivated -= OnHostDeactivated;
        }
    }

    /// <summary>
    /// Al perder el foco de la ventana no llega el KeyUp de las teclas
    /// mantenidas; se detiene el movimiento para no dejar la cámara derivando.
    /// </summary>
    private void OnHostDeactivated(object? sender, EventArgs e) => StopCameraMotion();

    /// <summary>
    /// Da el foco al visor al entrar en 3D para que WASD/QE funcionen sin
    /// exigir un clic previo. Se difiere hasta que el control sea visible.
    /// </summary>
    private void FocusView()
    {
        if (!IsLoaded)
        {
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => Focus()));
    }

    private void FlyToHighlight()
    {
        if (!_pending_highlight_flight)
        {
            return;
        }

        _pending_highlight_flight = false;
        if (_view_model?.HighlightedBox is { } highlighted)
        {
            FlyToBox(highlighted);
        }
    }

    private void ApplyCamera()
    {
        if (_view_model is null || Viewport.Camera is not PerspectiveCamera camera)
        {
            camera = new PerspectiveCamera
            {
                FieldOfView = Scene3DCameraPlanner.default_field_of_view_degrees,
                NearPlaneDistance = Scene3DCameraPlanner.near_plane_centimeters,
                FarPlaneDistance = Scene3DCameraPlanner.far_plane_centimeters
            };
            Viewport.Camera = camera;
        }

        if (_view_model is null)
        {
            return;
        }

        // Se reaplican en cada encuadre por si Helix creó su propia cámara.
        camera.NearPlaneDistance = Scene3DCameraPlanner.near_plane_centimeters;
        camera.FarPlaneDistance = Scene3DCameraPlanner.far_plane_centimeters;

        var view = _view_model.Camera;
        _is_applying_camera = true;
        try
        {
            camera.BeginAnimation(PerspectiveCamera.PositionProperty, null);
            camera.BeginAnimation(PerspectiveCamera.LookDirectionProperty, null);
            camera.Position = view.Position;
            camera.LookDirection = view.Target - view.Position;
            camera.UpDirection = view.UpDirection;
        }
        finally
        {
            _is_applying_camera = false;
        }

        UpdateWallVisibility();
        UpdateRoomVisibility();

        if (_resize_handle_visual is not null && _drag_mode != Scene3DDragMode.Resize)
        {
            BuildResizeHandles();
        }
    }

    private void FlyToBox(Scene3DBox box)
    {
        if (_view_model is null)
        {
            return;
        }

        // El vuelo anima la cámara desde la posición actual. Si el cambio de
        // Camera se aplicara de inmediato, la animación partiría del destino.
        _suppress_camera_apply = true;
        try
        {
            _view_model.FocusOn(box.Id);
        }
        finally
        {
            _suppress_camera_apply = false;
        }

        AnimateCamera(_view_model.Camera);
    }

    private void AnimateCamera(Scene3DCameraView view)
    {
        if (Viewport.Camera is not PerspectiveCamera camera)
        {
            ApplyCamera();
            return;
        }

        var duration = new Duration(
            TimeSpan.FromMilliseconds(Scene3DCameraPlanner.flight_duration_milliseconds));
        var easing = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var from_position = camera.Position;
        var from_look_direction = camera.LookDirection;
        var target_look_direction = view.Target - view.Position;

        // La base queda en el encuadre final y la animación se detiene al
        // terminar. Así el reloj no retiene la cámara y Helix puede orbitar.
        camera.Position = view.Position;
        camera.LookDirection = target_look_direction;
        camera.UpDirection = view.UpDirection;

        var position = new Point3DAnimation(from_position, view.Position, duration)
        {
            EasingFunction = easing,
            FillBehavior = FillBehavior.Stop
        };
        var look_direction = new Vector3DAnimation(
            from_look_direction,
            target_look_direction,
            duration)
        {
            EasingFunction = easing,
            FillBehavior = FillBehavior.Stop
        };

        camera.BeginAnimation(
            PerspectiveCamera.PositionProperty,
            position,
            HandoffBehavior.SnapshotAndReplace);
        camera.BeginAnimation(
            PerspectiveCamera.LookDirectionProperty,
            look_direction,
            HandoffBehavior.SnapshotAndReplace);
    }

    private void OnViewportPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _mouse_down_position = e.GetPosition(Viewport);
        Focus();

        if (_view_model is null)
        {
            return;
        }

        var hits = FindHits(_mouse_down_position);
        var previous_id = _view_model.SelectedId;
        if (hits.ResizeGrip is { } grip && _view_model.SelectedBox is { } resize_box && grip.SpaceId == resize_box.Id)
        {
            BeginResizeDrag(grip, CurrentBox(resize_box.Id) ?? resize_box);
            e.Handled = true;
            return;
        }

        if (hits.MoveHandleBox is { } move_handle_box)
        {
            _view_model.Select(move_handle_box.Id);
            if (previous_id != move_handle_box.Id)
            {
                SpaceSelected?.Invoke(move_handle_box.Id);
            }

            BeginTransformDrag(Scene3DDragMode.MoveVertically, move_handle_box);
            e.Handled = true;
            return;
        }

        // Primer clic: el mueble principal; con él seleccionado, el siguiente
        // clic baja al sub mueble que está bajo el mouse.
        var selected_id = Scene3DSelectionResolver.Resolve(hits.Boxes, _boxes_by_id, previous_id);
        _view_model.Select(selected_id);
        if (previous_id != _view_model.SelectedId)
        {
            SpaceSelected?.Invoke(_view_model.SelectedId);
        }

        if (_view_model.SelectedId is Guid id
            && CurrentBox(id) is { IsRoom: false } box
            && _view_model.CanMoveSelected)
        {
            _drag_vertical = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            BeginTransformDrag(Scene3DDragMode.Move, box);
        }

        e.Handled = true;
    }

    /// <summary>Caja vigente de un espacio, con los cambios del editor ya aplicados.</summary>
    private Scene3DBox? CurrentBox(Guid space_id) =>
        _visuals.FirstOrDefault(item => item.Box.Id == space_id)?.Box;

    /// <summary>
    /// Todo lo que atraviesa el rayo del mouse, del más cercano al más lejano:
    /// asas de redimensión, flecha vertical y cajas de espacios. Las caras
    /// ocultas (sin material) no se cuentan.
    /// </summary>
    private Scene3DHits FindHits(Point position)
    {
        var results = new List<(double Distance, Visual3D Visual, Model3D? Model)>();
        VisualTreeHelper.HitTest(
            Viewport.Viewport,
            null,
            result =>
            {
                if (result is RayMeshGeometry3DHitTestResult mesh_hit)
                {
                    results.Add((mesh_hit.DistanceToRayOrigin, mesh_hit.VisualHit, mesh_hit.ModelHit));
                }

                return HitTestResultBehavior.Continue;
            },
            new PointHitTestParameters(position));

        Scene3DResizeGrip? grip = null;
        Scene3DBox? move_handle_box = null;
        var boxes = new List<Scene3DBox>();
        foreach (var (_, visual, model) in results.OrderBy(result => result.Distance))
        {
            if (model is GeometryModel3D geometry
                && _resize_handles_by_model.TryGetValue(geometry, out var hit_grip))
            {
                grip ??= hit_grip;
            }
            else if (_move_handles_by_visual.TryGetValue(visual, out var handle_box))
            {
                move_handle_box ??= handle_box;
            }
            else if (_boxes_by_visual.TryGetValue(visual, out var box))
            {
                boxes.Add(box);
            }
        }

        // Las asas y la flecha están sobre el mueble: tienen prioridad aunque
        // el rayo toque antes una cara del contenedor.
        return new Scene3DHits(grip, move_handle_box, boxes);
    }

    private void OnViewportMouseMove(object sender, MouseEventArgs e)
    {
        if (_drag_mode == Scene3DDragMode.None
            || e.LeftButton != MouseButtonState.Pressed
            || _drag_start_box is null)
        {
            return;
        }

        var position = e.GetPosition(Viewport);
        if (!_is_transform_dragging
            && Math.Abs(position.X - _mouse_down_position.X) <= click_drag_threshold_pixels
            && Math.Abs(position.Y - _mouse_down_position.Y) <= click_drag_threshold_pixels)
        {
            return;
        }

        _is_transform_dragging = true;
        Viewport.CaptureMouse();
        var box = _drag_start_box;
        Scene3DBox transformed_box;
        if (_drag_mode == Scene3DDragMode.Resize)
        {
            if (ResizeFromPointer(position) is not { } resized)
            {
                return;
            }

            transformed_box = resized;
        }
        else if (_drag_mode == Scene3DDragMode.MoveVertically
            || (_drag_mode == Scene3DDragMode.Move && _drag_vertical))
        {
            var camera = Viewport.Camera as PerspectiveCamera;
            if (camera is null || Viewport.ActualHeight <= 0)
            {
                return;
            }

            var distance = (camera.Position - new Point3D(box.CenterX, box.CenterY, box.CenterZ)).Length;
            var world_per_pixel = 2 * distance
                * Math.Tan(camera.FieldOfView * Math.PI / 360)
                / Viewport.ActualHeight;
            var delta_y = -((position.Y - _mouse_down_position.Y) * world_per_pixel);
            transformed_box = Scene3DPlacementCalculator.ResolveMove(
                box,
                Scene3DTransformCalculator.Move(box, 0, delta_y, 0),
                [],
                floor_elevation_centimeters: 0,
                snap_to_floor: false);
        }
        else if (TryGetPointerOnDragPlane(position, out var pointer))
        {
            var delta = pointer - _drag_start_intersection;
            transformed_box = Scene3DPlacementCalculator.ResolveMove(
                box,
                Scene3DTransformCalculator.Move(box, delta.X, 0, delta.Z),
                _view_model?.WallDetails ?? [],
                floor_elevation_centimeters: 0);
        }
        else
        {
            return;
        }

        _preview_box = transformed_box;
        ReplaceSpaceVisual(transformed_box);
        BuildVerticalMoveHandle();
        e.Handled = true;
    }

    /// <summary>
    /// Empieza a redimensionar desde un vértice. Se guarda cuántos píxeles
    /// avanza en pantalla un centímetro de cada eje del mueble para luego
    /// bloquear el arrastre en el eje que mejor sigue al mouse.
    /// </summary>
    private void BeginResizeDrag(Scene3DResizeGrip grip, Scene3DBox box)
    {
        _drag_mode = Scene3DDragMode.Resize;
        _drag_start_box = box;
        _preview_box = box;
        _is_transform_dragging = false;
        _active_resize_handle = grip;
        _resize_axis = null;
        _resize_screen_axes.Clear();

        var corner = new Point3D(grip.PositionX, grip.PositionY, grip.PositionZ);
        var corner_on_screen = Viewport3DHelper.Point3DtoPoint2D(Viewport.Viewport, corner);
        foreach (var axis in Enum.GetValues<Scene3DAxis>())
        {
            var (direction_x, direction_y, direction_z) = Scene3DResizeCalculator.AxisDirection(box, axis);
            var probe = corner + new Vector3D(
                direction_x * resize_probe_centimeters,
                direction_y * resize_probe_centimeters,
                direction_z * resize_probe_centimeters);
            var probe_on_screen = Viewport3DHelper.Point3DtoPoint2D(Viewport.Viewport, probe);
            if (!double.IsFinite(probe_on_screen.X) || !double.IsFinite(corner_on_screen.X))
            {
                continue;
            }

            _resize_screen_axes[axis] = (
                (probe_on_screen.X - corner_on_screen.X) / resize_probe_centimeters,
                (probe_on_screen.Y - corner_on_screen.Y) / resize_probe_centimeters);
        }

        Viewport.Cursor = Cursors.SizeAll;
    }

    /// <summary>
    /// Calcula la caja mientras se arrastra un vértice. El primer movimiento
    /// fija el eje (ancho, alto o profundidad) y después solo cambia esa medida,
    /// salvo que esté activo «mantener proporciones».
    /// </summary>
    private Scene3DBox? ResizeFromPointer(Point position)
    {
        if (_drag_start_box is not { } box || _active_resize_handle is not { } grip)
        {
            return null;
        }

        var drag_x = position.X - _mouse_down_position.X;
        var drag_y = position.Y - _mouse_down_position.Y;
        _resize_axis ??= Scene3DResizeCalculator.ChooseAxis(drag_x, drag_y, _resize_screen_axes);
        if (_resize_axis is not Scene3DAxis axis || !_resize_screen_axes.TryGetValue(axis, out var screen_axis))
        {
            return null;
        }

        var distance = Scene3DResizeCalculator.DragDistance(drag_x, drag_y, screen_axis);
        return Scene3DResizeCalculator.Resize(
            box,
            grip,
            axis,
            distance,
            _view_model?.MaintainProportions == true);
    }

    private void BeginTransformDrag(
        Scene3DDragMode drag_mode,
        Scene3DBox box)
    {
        if (Viewport.Camera is not ProjectionCamera camera)
        {
            return;
        }

        _drag_mode = drag_mode;
        _drag_start_box = box;
        _preview_box = box;
        _is_transform_dragging = false;
        if (drag_mode == Scene3DDragMode.MoveVertically
            || (_drag_vertical && drag_mode == Scene3DDragMode.Move))
        {
            return;
        }

        _drag_plane_origin = new Point3D(box.CenterX, box.CenterY, box.CenterZ);
        _drag_plane_normal = new Vector3D(0, 1, 0);

        if (!TryGetPointerOnDragPlane(_mouse_down_position, out _drag_start_intersection))
        {
            _drag_plane_normal = camera.LookDirection;
            if (!TryGetPointerOnDragPlane(_mouse_down_position, out _drag_start_intersection))
            {
                _drag_mode = Scene3DDragMode.None;
                return;
            }
        }

    }

    private bool TryGetPointerOnDragPlane(Point position, out Point3D intersection)
    {
        Viewport3DHelper.Point2DtoPoint3D(
            Viewport.Viewport,
            position,
            out var near_point,
            out var far_point);
        return Scene3DTransformCalculator.TryIntersectRayPlane(
            near_point,
            far_point - near_point,
            _drag_plane_origin,
            _drag_plane_normal,
            out intersection);
    }

    private void OnViewportPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (TryMoveWithKey(e.Key, Keyboard.Modifiers))
        {
            HideHelpText();
            e.Handled = true;
        }
    }

    /// <summary>Indica si la ayuda de controles sigue visible bajo el visor.</summary>
    public bool IsHelpTextVisible => HelpText.Visibility == Visibility.Visible;

    private void HideHelpText() => HelpText.Visibility = Visibility.Collapsed;

    private void OnViewportPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (ReleaseKey(e.Key))
        {
            e.Handled = true;
        }
    }

    /// <summary>
    /// Al salir el foco del control se olvidan las teclas mantenidas. La
    /// comprobación se difiere porque el foco todavía no se movió del todo
    /// cuando se dispara el evento.
    /// </summary>
    private void OnViewLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!IsKeyboardFocusWithin)
            {
                StopCameraMotion();
            }
        }));
    }

    /// <summary>
    /// Registra una tecla de navegación mantenida y arranca el movimiento
    /// continuo. Devuelve <c>true</c> solo para WASD o Q/E, sin modificadores
    /// salvo Mayús.
    /// </summary>
    public bool TryMoveWithKey(Key key, ModifierKeys modifiers)
    {
        if (_view_model is null
            || (modifiers & ~ModifierKeys.Shift) != ModifierKeys.None
            || !_camera_motion.Press(key))
        {
            return false;
        }

        StartCameraMotion();
        return true;
    }

    /// <summary>
    /// Quita una tecla mantenida al soltarla. Devuelve <c>true</c> si esa tecla
    /// formaba parte del movimiento continuo.
    /// </summary>
    public bool ReleaseKey(Key key) => _camera_motion.Release(key);

    /// <summary>Olvida las teclas y la velocidad del movimiento continuo.</summary>
    public void ResetCameraMotion() => StopCameraMotion();

    /// <summary>
    /// Aplica el paso continuo correspondiente al tiempo transcurrido. Es
    /// público para poder probar el movimiento sin depender del temporizador.
    /// </summary>
    public void AdvanceCamera(double elapsed_seconds, bool fast)
    {
        if (_view_model is null)
        {
            return;
        }

        var step = _camera_motion.Advance(elapsed_seconds, fast);
        if (!step.IsActive)
        {
            return;
        }

        // Se copia el encuadre real antes de aplicar el paso para no perderlo.
        SyncCameraFromViewport();

        _suppress_camera_apply = true;
        try
        {
            MoveModel(step.ForwardCentimeters, forward: true);
            MoveModel(step.RightCentimeters, forward: false);
            if (step.HasOrbit)
            {
                _view_model.OrbitCamera(step.OrbitDegrees);
            }
        }
        finally
        {
            _suppress_camera_apply = false;
        }

        ApplyCamera();
    }

    /// <summary>
    /// Desplaza la cámara con el teclado. Antes sincroniza el zoom real del
    /// visor; Mayús multiplica el paso.
    /// </summary>
    public void MoveCamera(Scene3DMoveDirection direction, bool fast = false)
    {
        if (_view_model is null)
        {
            return;
        }

        SyncCameraFromViewport();
        var distance = Scene3DCameraNavigator.step_centimeters
            * (fast ? Scene3DCameraNavigator.fast_step_multiplier : 1);
        _view_model.MoveCamera(direction, distance);
        ApplyCamera();
    }

    private void MoveModel(double distance_centimeters, bool forward)
    {
        if (_view_model is null || distance_centimeters == 0)
        {
            return;
        }

        var direction = (forward, positive: distance_centimeters > 0) switch
        {
            (true, true) => Scene3DMoveDirection.Forward,
            (true, false) => Scene3DMoveDirection.Backward,
            (false, true) => Scene3DMoveDirection.Right,
            _ => Scene3DMoveDirection.Left
        };
        _view_model.MoveCamera(direction, Math.Abs(distance_centimeters));
    }

    private void StartCameraMotion()
    {
        if (_camera_timer.IsEnabled)
        {
            return;
        }

        _camera_clock.Restart();
        _camera_timer.Start();
    }

    private void StopCameraMotion()
    {
        _camera_timer.Stop();
        _camera_clock.Reset();
        _camera_motion.Reset();
    }

    private void OnCameraTick(object? sender, EventArgs e)
    {
        var elapsed = _camera_clock.Elapsed.TotalSeconds;
        _camera_clock.Restart();

        var fast = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        AdvanceCamera(elapsed, fast);

        if (!_camera_motion.HasKeys && !_camera_motion.IsSettling)
        {
            _camera_timer.Stop();
        }
    }

    /// <summary>Copia la cámara real del visor al modelo.</summary>
    private void SyncCameraFromViewport()
    {
        if (_view_model is null
            || Viewport.Camera is not PerspectiveCamera camera
            || camera.HasAnimatedProperties)
        {
            return;
        }

        var look_direction = camera.LookDirection;
        if (look_direction.LengthSquared < 1e-9)
        {
            return;
        }

        _view_model.SetCamera(new Scene3DCameraView(
            camera.Position,
            camera.Position + look_direction,
            camera.UpDirection));
    }

    private async void OnViewportMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var position = e.GetPosition(Viewport);
        if (_drag_mode != Scene3DDragMode.None)
        {
            var original_box = _drag_start_box;
            var transformed_box = _preview_box;
            var should_commit = _is_transform_dragging;
            EndTransformDrag();
            if (original_box is null || transformed_box is null || !should_commit)
            {
                _preview_box = null;
                BuildVerticalMoveHandle();
                if (original_box is not null && e.ClickCount > 1)
                {
                    FlyToBox(original_box);
                }

                return;
            }

            var transform = ToSpaceTransform(transformed_box);
            if (SpaceTransformCommitted is null
                || !await SpaceTransformCommitted.Invoke(transform))
            {
                _preview_box = null;
                ReplaceSpaceVisual(original_box);
                BuildVerticalMoveHandle();
            }

            return;
        }

        if (Math.Abs(position.X - _mouse_down_position.X) > click_drag_threshold_pixels
            || Math.Abs(position.Y - _mouse_down_position.Y) > click_drag_threshold_pixels)
        {
            return;
        }

        // La selección ya se resolvió al presionar el botón; aquí solo se
        // atiende el doble clic, que centra la cámara en lo seleccionado.
        if (e.ClickCount > 1 && _view_model?.SelectedBox is { } box)
        {
            FlyToBox(box);
        }
    }

    private void OnViewportPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _right_button_down_position = e.GetPosition(Viewport);
        Focus();
    }

    /// <summary>
    /// Clic derecho sobre un mueble o sub mueble: lo selecciona (si el mouse
    /// está sobre la selección actual, la conserva) y abre el menú con agregar
    /// artículo, crear sub espacio, editar, duplicar y eliminar.
    /// </summary>
    private void OnViewportMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        var position = e.GetPosition(Viewport);
        if (_view_model is null
            || _drag_mode != Scene3DDragMode.None
            || Math.Abs(position.X - _right_button_down_position.X) > click_drag_threshold_pixels
            || Math.Abs(position.Y - _right_button_down_position.Y) > click_drag_threshold_pixels)
        {
            return;
        }

        var previous_id = _view_model.SelectedId;
        var target_id = Scene3DSelectionResolver.ResolveContextTarget(
            FindHits(position).Boxes,
            _boxes_by_id,
            previous_id);
        if (target_id is not Guid space_id)
        {
            return;
        }

        _view_model.Select(space_id);
        if (previous_id != _view_model.SelectedId)
        {
            SpaceSelected?.Invoke(_view_model.SelectedId);
        }

        var menu = BuildSpaceContextMenu(space_id);
        menu.PlacementTarget = Viewport;
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private ContextMenu BuildSpaceContextMenu(Guid space_id)
    {
        var menu = new ContextMenu();
        menu.Items.Add(CreateMenuItem("Agregar artículo", Scene3DSpaceAction.AddItem, space_id));
        menu.Items.Add(CreateMenuItem("Crear sub espacio", Scene3DSpaceAction.AddSubspace, space_id));
        menu.Items.Add(CreateMenuItem("Editar", Scene3DSpaceAction.Edit, space_id));
        menu.Items.Add(CreateMenuItem("Duplicar…", Scene3DSpaceAction.Duplicate, space_id));
        menu.Items.Add(new Separator());
        var delete_item = CreateMenuItem("Eliminar", Scene3DSpaceAction.Delete, space_id);
        delete_item.SetResourceReference(Control.ForegroundProperty, "DangerBrush");
        menu.Items.Add(delete_item);
        return menu;
    }

    private MenuItem CreateMenuItem(string header, Scene3DSpaceAction action, Guid space_id)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => SpaceActionRequested?.Invoke(action, space_id);
        return item;
    }

    private void EndTransformDrag()
    {
        if (Viewport.IsMouseCaptured)
        {
            Viewport.ReleaseMouseCapture();
        }

        _drag_mode = Scene3DDragMode.None;
        _drag_start_box = null;
        _is_transform_dragging = false;
        _drag_vertical = false;
        _active_resize_handle = null;
        _resize_axis = null;
        Viewport.Cursor = null;
    }

    private static Scene3DSpaceTransform ToSpaceTransform(Scene3DBox box) =>
        new(
            box.Id,
            (decimal)(box.CenterX - (box.Width / 2)),
            (decimal)(box.CenterY - (box.Height / 2)),
            (decimal)(box.CenterZ - (box.Depth / 2)),
            (decimal)box.Width,
            (decimal)box.Height,
            (decimal)box.Depth,
            (decimal)box.RotationYDegrees);

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Scene3DViewModel.SelectedId))
        {
            UpdateMaterials();
            BuildVerticalMoveHandle();
            return;
        }

        if (e.PropertyName == nameof(Scene3DViewModel.SelectedBox))
        {
            if (_preview_box is null
                && _view_model?.SelectedBox is { } box
                && _visuals.FirstOrDefault(item => item.Box.Id == box.Id)?.Box != box)
            {
                ReplaceSpaceVisual(box);
            }
            else
            {
                UpdateMaterials();
                BuildVerticalMoveHandle();
            }
            return;
        }

        if (e.PropertyName == nameof(Scene3DViewModel.CanMoveSelected))
        {
            BuildVerticalMoveHandle();
            return;
        }

        // ResetCamera, FocusOn y OrbitCamera cambian el modelo; sin esto la
        // cámara del visor no se enteraba y Q/E no giraba la vista.
        if (e.PropertyName == nameof(Scene3DViewModel.Camera) && !_suppress_camera_apply)
        {
            ApplyCamera();
        }
    }

    private void UpdateMaterials()
    {
        if (_view_model is null)
        {
            return;
        }

        var selected_id = _view_model.SelectedId;
        var highlighted_id = _view_model.HighlightedId;
        var previous_selected_id = _applied_selected_id;
        var previous_highlighted_id = _applied_highlighted_id;

        foreach (var item in _visuals)
        {
            var is_selected = item.Box.Id == selected_id;
            var is_highlighted = item.Box.Id == highlighted_id;
            var was_selected = item.Box.Id == previous_selected_id;
            var was_highlighted = item.Box.Id == previous_highlighted_id;

            // Con 300 o más cajas, recrear todos los materiales en cada clic
            // cuesta caro: solo se refresca la caja que cambió de estado.
            if (is_selected == was_selected && is_highlighted == was_highlighted)
            {
                continue;
            }

            var material = Scene3DVisualBuilder.CreateMaterial(
                item.Box.IsFloor ? Scene3DSceneBuilder.floor_color : item.Box.Color,
                is_selected,
                item.Box.Opacity,
                is_highlighted);
            foreach (var model in item.Models)
            {
                model.Material = material;
                model.BackMaterial = material;
            }

            // Las caras ocultas tienen material nulo; se refresca solo el
            // material visible de la caja que cambió antes de aplicar el corte.
            foreach (var face in _room_faces.Where(face => face.SpaceId == item.Box.Id))
            {
                face.VisibleMaterial = face.Face.Model.Material;
                face.IsHidden = false;
            }
        }

        _applied_selected_id = selected_id;
        _applied_highlighted_id = highlighted_id;
        UpdateRoomVisibility();
    }

    /// <summary>
    /// Sombras de contacto bajo los muebles (T-12.12): una sola malla plana y
    /// translúcida, sin luces extra. Se rehace solo cuando cambian las cajas.
    /// </summary>
    private void BuildContactShadows()
    {
        if (_shadow_visual is not null)
        {
            Viewport.Children.Remove(_shadow_visual);
            _shadow_visual = null;
        }

        var mesh = Scene3DContactShadows.Build(_visuals.Select(item => item.Box).ToList());
        if (mesh.Positions.Count == 0)
        {
            return;
        }

        _shadow_visual = new ModelVisual3D
        {
            Content = new GeometryModel3D(mesh, ContactShadowMaterial)
        };
        Viewport.Children.Add(_shadow_visual);
    }

    private static readonly Material ContactShadowMaterial = CreateContactShadowMaterial();

    private static Material CreateContactShadowMaterial()
    {
        var brush = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0));
        brush.Freeze();
        var material = new DiffuseMaterial(brush);
        material.Freeze();
        return material;
    }

    /// <summary>Altura de paredes elegida: completa, media o baja («casa de muñecas»).</summary>
    private void OnWallHeightChanged(object sender, SelectionChangedEventArgs e)
    {
        _wall_height_factor = (sender as ComboBox)?.SelectedIndex switch
        {
            1 => 0.5,
            2 => 0.2,
            _ => 1
        };
        if (_view_model is null || Math.Abs(_view_model.WallHeightFactor - _wall_height_factor) < 0.001)
        {
            return;
        }

        _view_model.ApplyWallHeight(_wall_height_factor);
        BuildWalls();
        MoveTranslucentVisualsToEnd();
    }

    private void ReplaceSpaceVisual(Scene3DBox box)
    {
        var index = _visuals.FindIndex(item => item.Box.Id == box.Id);
        if (index < 0)
        {
            return;
        }

        var previous = _visuals[index];
        Viewport.Children.Remove(previous.Visual);
        _boxes_by_visual.Remove(previous.Visual);
        _room_faces.RemoveAll(face => face.SpaceId == box.Id);

        var updated = Scene3DVisualBuilder.BuildVisual(box);
        _visuals[index] = updated;
        Viewport.Children.Insert(index, updated.Visual);
        if (!box.IsFloor)
        {
            _boxes_by_visual[updated.Visual] = box;
        }

        foreach (var face in updated.Faces)
        {
            _room_faces.Add(new RoomFaceVisual(
                box.Id,
                box.IsRoom,
                face,
                face.Model.Material));
        }

        // El visual nuevo se construye sin selección ni resaltado: se fuerza
        // una aplicación completa para que recupere el estado actual.
        _applied_selected_id = null;
        _applied_highlighted_id = null;
        UpdateMaterials();
        BuildVerticalMoveHandle();
        BuildContactShadows();
        MoveTranslucentVisualsToEnd();
    }

    public async Task<bool> CommitSelectedEditorTransformAsync()
    {
        var view_model = _view_model;
        if (view_model?.HasPendingEditorTransform != true
            || view_model.SelectedBox is not { } box)
        {
            return true;
        }

        if (SpaceTransformCommitted is null
            || !await SpaceTransformCommitted.Invoke(ToSpaceTransform(box)))
        {
            return false;
        }

        if (ReferenceEquals(_view_model, view_model))
        {
            view_model.MarkEditorTransformCommitted();
        }

        return true;
    }

    public void RevertSelectedEditorTransform() => _view_model?.RevertEditorTransform();

    private async void OnEditorTransformCommitRequested(object? sender, EventArgs e)
    {
        if (!await CommitSelectedEditorTransformAsync())
        {
            _view_model?.RevertEditorTransform();
        }
    }

    /// <summary>
    /// Oculta las caras laterales de los contenedores que la cámara mira desde
    /// afuera, para que su contenido quede visible sin transparencias.
    /// </summary>
    private void UpdateRoomVisibility()
    {
        if (_room_faces.Count == 0)
        {
            return;
        }

        var camera = Viewport.Camera as ProjectionCamera;
        var focus = camera is null ? default : GetCameraFocus(camera);
        foreach (var face in _room_faces)
        {
            if (!face.IsRoom)
            {
                continue;
            }

            var covered_by_door = _wall_visuals.Any(wall =>
                wall.Wall.SpaceId == face.SpaceId
                && Scene3DWallCulling.IsFaceCoveredByDoor(face.Face, wall.Wall))
                || _opening_markers.Any(opening =>
                    opening.SpaceId == face.SpaceId
                    && Scene3DWallCulling.IsFaceCoveredByDoor(face.Face, opening));
            var hide = covered_by_door
                || (camera is not null
                    && Scene3DWallCulling.ShouldHideFace(
                        face.Face,
                        camera.Position.X,
                        camera.Position.Z,
                        focus.X,
                        focus.Z));
            if (face.IsHidden == hide)
            {
                continue;
            }

            face.IsHidden = hide;
            Material? material = hide ? null : face.VisibleMaterial;
            face.Face.Model.Material = material;
            face.Face.Model.BackMaterial = material;
        }
    }

    private void OnFocusSelection(object sender, RoutedEventArgs e) => FlyToSelection();

    private void OnResetView(object sender, RoutedEventArgs e) => ResetView();

    /// <summary>
    /// Cara lateral de un contenedor con su material original. Al ocultarla se
    /// quitan los materiales y al mostrarla se restauran.
    /// </summary>
    private sealed class RoomFaceVisual
    {
        public RoomFaceVisual(
            Guid space_id,
            bool is_room,
            Scene3DFace face,
            Material? visible_material)
        {
            SpaceId = space_id;
            IsRoom = is_room;
            Face = face;
            VisibleMaterial = visible_material;
        }

        public Guid SpaceId { get; }

        public bool IsRoom { get; }

        public Scene3DFace Face { get; }

        public Material? VisibleMaterial { get; set; }

        public bool IsHidden { get; set; }
    }

    /// <summary>
    /// Tramo de pared con su material original. Al recortarlo se quitan los
    /// materiales (WPF deja de dibujarlo) y se muestra su zócalo bajo, si lo
    /// tiene; al mostrarlo se restauran.
    /// </summary>
    private sealed class WallVisual
    {
        public WallVisual(Scene3DWallBox wall)
        {
            Wall = wall;
            Visual = Scene3DVisualBuilder.BuildVisual(wall.Box);
            VisibleMaterial = Visual.Model.Material;
            if (wall.StartsAtFloor && !wall.IsDoor)
            {
                // El zócalo empieza sin material: solo se ve cuando el tramo se recorta.
                var cutaway_box = Scene3DWallCulling.CreateCutawayBox(wall);
                Cutaway = Scene3DVisualBuilder.BuildVisual(cutaway_box).Model;
                Cutaway.Material = null;
                Cutaway.BackMaterial = null;
            }
        }

        public Scene3DWallBox Wall { get; }

        public Scene3DVisual Visual { get; }

        public Material? VisibleMaterial { get; }

        public GeometryModel3D? Cutaway { get; }

        public bool IsHidden { get; set; }
    }

    private sealed record Scene3DHits(
        Scene3DResizeGrip? ResizeGrip,
        Scene3DBox? MoveHandleBox,
        IReadOnlyList<Scene3DBox> Boxes);

    private enum Scene3DDragMode
    {
        None,
        Move,
        MoveVertically,
        Resize
    }
}
