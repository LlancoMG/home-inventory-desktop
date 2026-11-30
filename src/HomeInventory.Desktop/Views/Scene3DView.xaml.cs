using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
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
/// descendientes atenuados con HelixToolkit.Wpf, encuadra la cámara, permite
/// orbitar y vuelve a encuadrar con animación al seleccionar o al abrir un
/// resultado de búsqueda. Se usa dentro de <see cref="Scene3DWindow"/> y en el
/// área central de <c>MainWindow</c>.
/// </summary>
public partial class Scene3DView : UserControl
{
    private const double click_drag_threshold_pixels = 4;

    private readonly List<Scene3DVisual> _visuals = [];
    private readonly List<WallVisual> _wall_visuals = [];
    private readonly List<RoomFaceVisual> _room_faces = [];
    private readonly List<ModelVisual3D> _marker_visuals = [];
    private readonly Dictionary<Visual3D, Scene3DBox> _boxes_by_visual = [];
    private readonly Scene3DCameraMotion _camera_motion = new();
    private readonly Stopwatch _camera_clock = new();
    private readonly DispatcherTimer _camera_timer;
    private Scene3DViewModel? _view_model;
    private ModelVisual3D? _wall_visual;
    private Point _mouse_down_position;
    private bool _pending_highlight_flight;
    private bool _suppress_camera_apply;

    public Scene3DView()
    {
        InitializeComponent();

        // La órbita usa el botón izquierdo; un clic sin arrastre sigue
        // seleccionando gracias al umbral de movimiento.
        Viewport.RotateGesture = new MouseGesture(MouseAction.LeftClick);

        // El corte de paredes sigue a la cámara real del visor, así también se
        // actualiza al orbitar con el mouse y durante los vuelos animados.
        Viewport.CameraChanged += OnViewportCameraChanged;

        // Helix marca el evento al orbitar; con handledEventsToo el clic final
        // igual llega para seleccionar una caja.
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
        if (_view_model is not null)
        {
            _view_model.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _view_model = new Scene3DViewModel(
            layout,
            viewed_space_id,
            highlight_space_id,
            item_counts);
        _view_model.Select(selected_space_id);
        DataContext = _view_model;
        _view_model.PropertyChanged += OnViewModelPropertyChanged;
        BuildScene();

        _pending_highlight_flight = _view_model.HasHighlight;
        FlyToHighlight();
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
        foreach (var item in _visuals)
        {
            Viewport.Children.Remove(item.Visual);
        }

        _visuals.Clear();
        _room_faces.Clear();
        _boxes_by_visual.Clear();

        if (_view_model is null)
        {
            return;
        }

        foreach (var item in Scene3DVisualBuilder.Build(_view_model.Boxes))
        {
            _visuals.Add(item);
            foreach (var face in item.Faces)
            {
                _room_faces.Add(new RoomFaceVisual(face, face.Model.Material));
            }

            if (!item.Box.IsFloor)
            {
                // El piso no es seleccionable: al hacer clic en él se limpia la
                // selección en vez de marcar el espacio actual.
                _boxes_by_visual[item.Visual] = item.Box;
            }

            Viewport.Children.Add(item.Visual);
        }

        UpdateMaterials();
        BuildWalls();
        BuildMarkers();
        ApplyCamera();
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

        if (_view_model is null || _view_model.WallDetails.Count == 0)
        {
            return;
        }

        var group = new Model3DGroup();
        foreach (var wall in _view_model.WallDetails)
        {
            var visual = new WallVisual(wall);
            _wall_visuals.Add(visual);
            group.Children.Add(visual.Visual.Model);
        }

        _wall_visual = new ModelVisual3D { Content = group };
        Viewport.Children.Add(_wall_visual);
        UpdateWallVisibility();
    }

    /// <summary>
    /// Aplica el corte estilo Sims: la cámara oculta las paredes que mira desde
    /// afuera y deja visibles las del fondo, de modo que el interior y los
    /// muebles quedan a la vista. El piso nunca se toca.
    /// </summary>
    private void UpdateWallVisibility()
    {
        if (_wall_visuals.Count == 0)
        {
            return;
        }

        var camera = Viewport.Camera as ProjectionCamera;
        foreach (var wall in _wall_visuals)
        {
            var hide = camera is not null
                && Scene3DWallCulling.ShouldHide(
                    wall.Wall,
                    camera.Position.X,
                    camera.Position.Z);
            if (wall.IsHidden == hide)
            {
                continue;
            }

            wall.IsHidden = hide;
            Material? material = hide ? null : wall.VisibleMaterial;
            wall.Visual.Model.Material = material;
            wall.Visual.Model.BackMaterial = material;
        }
    }

    private void OnViewportCameraChanged(object? sender, RoutedEventArgs e)
    {
        UpdateWallVisibility();
        UpdateRoomVisibility();
    }

    /// <summary>
    /// Reconstruye los marcadores de artículos. Se hace aparte de las cajas
    /// para que el interruptor «Artículos» pueda ocultarlos sin recargar la
    /// escena ni perder la selección.
    /// </summary>
    private void BuildMarkers()
    {
        foreach (var visual in _marker_visuals)
        {
            Viewport.Children.Remove(visual);
        }

        _marker_visuals.Clear();
        if (_view_model is null || !_view_model.ShowItemMarkers)
        {
            return;
        }

        foreach (var marker in _view_model.Markers)
        {
            var visual = Scene3DVisualBuilder.CreateMarkerVisual(marker);
            _marker_visuals.Add(visual);
            Viewport.Children.Add(visual);
        }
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
                NearPlaneDistance = 1,
                FarPlaneDistance = 1_000_000
            };
            Viewport.Camera = camera;
        }

        if (_view_model is null)
        {
            return;
        }

        var view = _view_model.Camera;
        camera.BeginAnimation(PerspectiveCamera.PositionProperty, null);
        camera.BeginAnimation(PerspectiveCamera.LookDirectionProperty, null);
        camera.Position = view.Position;
        camera.LookDirection = view.Target - view.Position;
        camera.UpDirection = view.UpDirection;
        UpdateWallVisibility();
        UpdateRoomVisibility();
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
    }

    private void OnViewportPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (TryMoveWithKey(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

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

        // La órbita del mouse mueve la cámara real sin pasar por el modelo;
        // se copia antes de aplicar el paso para no perder ese encuadre.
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
    /// Desplaza la cámara con el teclado. Antes sincroniza la posición que
    /// dejó la órbita del mouse; Mayús multiplica el paso.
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

    /// <summary>Copia la cámara real del visor al modelo tras una órbita.</summary>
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

    private void OnViewportMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var position = e.GetPosition(Viewport);
        if (Math.Abs(position.X - _mouse_down_position.X) > click_drag_threshold_pixels
            || Math.Abs(position.Y - _mouse_down_position.Y) > click_drag_threshold_pixels)
        {
            return;
        }

        var box = FindBox(position);
        var previous_id = _view_model?.SelectedId;
        _view_model?.Select(box?.Id);
        if (previous_id != box?.Id)
        {
            SpaceSelected?.Invoke(box?.Id);
        }

        if (box is not null && e.ClickCount > 1)
        {
            FlyToBox(box);
        }
    }

    private Scene3DBox? FindBox(Point position)
    {
        var visual = Viewport3DHelper.FindNearestVisual(Viewport.Viewport, position);
        return visual is not null && _boxes_by_visual.TryGetValue(visual, out var box)
            ? box
            : null;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Scene3DViewModel.SelectedId) or nameof(Scene3DViewModel.SelectedBox))
        {
            UpdateMaterials();
            return;
        }

        if (e.PropertyName == nameof(Scene3DViewModel.ShowItemMarkers))
        {
            BuildMarkers();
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

        foreach (var item in _visuals)
        {
            var material = Scene3DVisualBuilder.CreateMaterial(
                item.Box.Color,
                item.Box.Id == _view_model.SelectedId,
                item.Box.Opacity,
                item.Box.Id == _view_model.HighlightedId);
            foreach (var model in item.Models)
            {
                model.Material = material;
                model.BackMaterial = material;
            }
        }

        // Las caras ocultas tienen material nulo; se refresca el material
        // visible de todas antes de volver a aplicar el corte.
        foreach (var face in _room_faces)
        {
            face.VisibleMaterial = face.Face.Model.Material;
            face.IsHidden = false;
        }

        UpdateRoomVisibility();
    }

    /// <summary>
    /// Oculta las paredes laterales de las habitaciones que la cámara mira desde
    /// afuera. El piso y las paredes del fondo quedan visibles, así se ve el
    /// interior aunque la habitación sea una caja.
    /// </summary>
    private void UpdateRoomVisibility()
    {
        if (_room_faces.Count == 0)
        {
            return;
        }

        var camera = Viewport.Camera as ProjectionCamera;
        foreach (var face in _room_faces)
        {
            var hide = camera is not null
                && Scene3DWallCulling.ShouldHideFace(
                    face.Face,
                    camera.Position.X,
                    camera.Position.Z);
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
    /// Cara lateral de una habitación con su material original. Al ocultarla se
    /// quitan los materiales y al mostrarla se restauran.
    /// </summary>
    private sealed class RoomFaceVisual
    {
        public RoomFaceVisual(Scene3DFace face, Material? visible_material)
        {
            Face = face;
            VisibleMaterial = visible_material;
        }

        public Scene3DFace Face { get; }

        public Material? VisibleMaterial { get; set; }

        public bool IsHidden { get; set; }
    }

    /// <summary>
    /// Tramo de pared con su material original. Al ocultarlo se quitan los
    /// materiales (WPF deja de dibujarlo) y al mostrarlo se restauran.
    /// </summary>
    private sealed class WallVisual
    {
        public WallVisual(Scene3DWallBox wall)
        {
            Wall = wall;
            Visual = Scene3DVisualBuilder.BuildVisual(wall.Box);
            VisibleMaterial = Visual.Model.Material;
        }

        public Scene3DWallBox Wall { get; }

        public Scene3DVisual Visual { get; }

        public Material? VisibleMaterial { get; }

        public bool IsHidden { get; set; }
    }
}
