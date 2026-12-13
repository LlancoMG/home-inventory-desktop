using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using HomeInventory.Application.Search;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Desktop.Views;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop;

public partial class MainWindow : Window
{
    private const int hwnd_topmost = -1;
    private const uint swp_nosize = 0x0001;
    private const uint swp_nomove = 0x0002;
    private const uint swp_noactivate = 0x0010;
    private const double plan_drag_threshold_pixels = 3;

    private readonly MainViewModel _view_model;
    private bool _allow_close;
    private bool _is_plan_panning;
    private bool _is_plan_zoom_anchored;
    private double _plan_zoom_snapshot = 1.0;
    private Point _plan_pan_origin;
    private PlanSpaceViewModel? _plan_drag_space;
    private Point _plan_drag_origin_pixels;
    private decimal _plan_drag_origin_x;
    private decimal _plan_drag_origin_z;
    private FrameworkElement? _plan_drag_element;
    private bool _plan_drag_has_moved;
    private bool _is_plan_selecting;
    private Point _plan_selection_origin;
    private (int WallIndex, bool IsStart)? _plan_wall_endpoint_edit;
    private Point _plan_wall_endpoint_press_position;
    private bool _plan_wall_endpoint_has_moved;
    private Point _space_draft_press_position;
    private bool _is_space_draft_dragging;
    private PlanSpaceViewModel? _plan_resize_space;
    private string _plan_resize_handle = string.Empty;
    private Point _plan_resize_origin_pixels;
    private PlanResizeStart _plan_resize_start;
    private PlanSpaceViewModel? _plan_rotate_space;
    private Point _plan_rotate_center;
    private double _plan_rotate_start_angle;
    private decimal _plan_rotate_start_degrees;
    private bool _plan_transform_has_moved;
    private Point _plan_context_position;
    private PlanItemDragData? _item_drag_payload;
    private Point _item_drag_origin;
    private SearchResultDto? _search_drag_candidate;

    private readonly record struct PlanResizeStart(
        decimal PositionX,
        decimal PositionZ,
        decimal Width,
        decimal Depth,
        decimal RotationYDegrees);

    public MainWindow(MainViewModel view_model)
    {
        InitializeComponent();
        _view_model = view_model ?? throw new ArgumentNullException(nameof(view_model));
        DataContext = _view_model;
        _view_model.PropertyChanged += OnViewModelPropertyChanged;
        _view_model.QuickAddCompleted += (_, _) => QuickAddNameBox.Focus();
        SceneView.SpaceSelected += OnScene3DSpaceSelected;
        SceneView.SpaceTransformCommitted += OnScene3DSpaceTransformCommitted;
        SceneView.SpaceActionRequested += OnScene3DSpaceActionRequested;
        Loaded += OnLoaded;
    }

    /// <summary>
    /// Se dispara cuando el usuario cierra la ventana y la app queda en la
    /// bandeja. La primera vez sirve para avisar que el servidor sigue activo.
    /// </summary>
    public event EventHandler? HiddenToTray;

    /// <summary>Se eligió cerrar la sesión al cerrar la ventana.</summary>
    public event EventHandler? LogoutRequested;

    /// <summary>Se eligió salir de la aplicación al cerrar la ventana.</summary>
    public event EventHandler? ExitRequested;

    /// <summary>
    /// Pregunta qué hacer al cerrar (salir, segundo plano o cerrar sesión). Sin
    /// pregunta, la ventana pasa a la bandeja como antes.
    /// </summary>
    public Func<CloseChoice>? ChooseOnClose { get; set; }

    /// <summary>
    /// Si es <c>false</c> (por ejemplo, porque no se pudo crear el icono de la
    /// bandeja), cerrar la ventana termina la aplicación.
    /// </summary>
    public bool HideOnClose { get; set; } = true;

    /// <summary>
    /// Habilita el cierre real de la ventana durante la salida de la aplicación.
    /// </summary>
    public void AllowClose() => _allow_close = true;

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allow_close && HideOnClose)
        {
            e.Cancel = true;
            var choice = ChooseOnClose?.Invoke() ?? CloseChoice.KeepInBackground;
            switch (choice)
            {
                case CloseChoice.KeepInBackground:
                    Hide();
                    HiddenToTray?.Invoke(this, EventArgs.Empty);
                    break;
                case CloseChoice.Logout:
                    // Fuera del evento de cierre: salir vuelve a cerrar esta ventana.
                    Dispatcher.BeginInvoke(() => LogoutRequested?.Invoke(this, EventArgs.Empty));
                    break;
                case CloseChoice.Exit:
                    Dispatcher.BeginInvoke(() => ExitRequested?.Invoke(this, EventArgs.Empty));
                    break;
            }

            return;
        }

        base.OnClosing(e);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e) => await _view_model.InitializeAsync();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.Scene3DRevision):
                ReloadScene3D();
                break;
            case nameof(MainViewModel.Scene3DSelectedSpaceId):
                SceneView.SelectSpace(_view_model.Scene3DSelectedSpaceId);
                break;
            case nameof(MainViewModel.PlanLevelLabel):
                // Al cambiar de nivel se vuelve al inicio del plano: evita
                // conservar un desplazamiento de otro nivel y verlo recortado.
                Dispatcher.BeginInvoke(() => ScrollPlanToHome(), DispatcherPriority.Loaded);
                break;
            case nameof(MainViewModel.PlanZoom):
                OnPlanZoomChanged();
                break;
            case nameof(MainViewModel.PlanRotation):
                Dispatcher.BeginInvoke(() => ClampPlanOffsets(), DispatcherPriority.Loaded);
                break;
            case nameof(MainViewModel.ActivePlanTool):
                ResetSpaceDraftDrag();
                UpdatePlanCursor();
                break;
        }
    }

    /// <summary>
    /// Vuelve al inicio del plano: con el margen de paneo, el inicio es el
    /// contenido centrado en la ventana.
    /// </summary>
    private void ScrollPlanToHome()
    {
        PlanScrollViewer.UpdateLayout();
        PlanScrollViewer.ScrollToHorizontalOffset(PlanViewportCalculator.CalculateCenteredOffset(
            PlanScrollViewer.ExtentWidth,
            PlanScrollViewer.ViewportWidth));
        PlanScrollViewer.ScrollToVerticalOffset(PlanViewportCalculator.CalculateCenteredOffset(
            PlanScrollViewer.ExtentHeight,
            PlanScrollViewer.ViewportHeight));
    }

    /// <summary>
    /// Agrega media ventana de margen alrededor del lienzo para poder desplazar
    /// el plano libremente con cualquier zoom. Conserva la vista actual.
    /// </summary>
    private void OnPlanScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var margin_x = PlanViewportCalculator.CalculatePanMargin(e.NewSize.Width);
        var margin_y = PlanViewportCalculator.CalculatePanMargin(e.NewSize.Height);
        var previous_margin = PlanCanvas.Margin;
        if (previous_margin.Left == margin_x && previous_margin.Top == margin_y)
        {
            return;
        }

        var is_first_layout = previous_margin.Left == 0 && previous_margin.Top == 0;
        var horizontal_offset = PlanScrollViewer.HorizontalOffset + margin_x - previous_margin.Left;
        var vertical_offset = PlanScrollViewer.VerticalOffset + margin_y - previous_margin.Top;
        PlanCanvas.Margin = new Thickness(margin_x, margin_y, margin_x, margin_y);
        PlanScrollViewer.UpdateLayout();
        if (is_first_layout)
        {
            ScrollPlanToHome();
            return;
        }

        PlanScrollViewer.ScrollToHorizontalOffset(horizontal_offset);
        PlanScrollViewer.ScrollToVerticalOffset(vertical_offset);
    }

    /// <summary>
    /// Los botones de zoom y el enfoque cambian el zoom sin un punto de anclaje;
    /// se usa el centro de la ventana para que el plano no se vaya a una esquina.
    /// </summary>
    private void OnPlanZoomChanged()
    {
        var previous_zoom = _plan_zoom_snapshot;
        var previous_origin_x = _view_model.PlanOriginX;
        var previous_origin_y = _view_model.PlanOriginY;
        _plan_zoom_snapshot = _view_model.PlanZoom;
        if (_is_plan_zoom_anchored || previous_zoom <= 0)
        {
            Dispatcher.BeginInvoke(() => ClampPlanOffsets(), DispatcherPriority.Loaded);
            return;
        }

        var horizontal_offset = PlanScrollViewer.HorizontalOffset;
        var vertical_offset = PlanScrollViewer.VerticalOffset;
        Dispatcher.BeginInvoke(
            () =>
            {
                // Si otra acción ya movió la vista (centrar un espacio, ajustar
                // a la ventana), se respeta ese desplazamiento.
                if (PlanScrollViewer.HorizontalOffset != horizontal_offset
                    || PlanScrollViewer.VerticalOffset != vertical_offset)
                {
                    ClampPlanOffsets();
                    return;
                }

                var (zoomed_horizontal, zoomed_vertical) = CalculatePlanZoomOffsets(
                    horizontal_offset,
                    vertical_offset,
                    new Point(PlanScrollViewer.ViewportWidth / 2, PlanScrollViewer.ViewportHeight / 2),
                    previous_zoom,
                    previous_origin_x,
                    previous_origin_y);
                PlanCanvas.UpdateLayout();
                PlanScrollViewer.ScrollToHorizontalOffset(zoomed_horizontal);
                PlanScrollViewer.ScrollToVerticalOffset(zoomed_vertical);
                ClampPlanOffsets();
            },
            DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Desplazamientos que mantienen fijo el punto <paramref name="anchor"/> del
    /// viewport al pasar del zoom anterior al actual. El margen de paneo se suma
    /// al origen porque el lienzo empieza después de él.
    /// </summary>
    private (double HorizontalOffset, double VerticalOffset) CalculatePlanZoomOffsets(
        double horizontal_offset,
        double vertical_offset,
        Point anchor,
        double previous_zoom,
        double previous_origin_x,
        double previous_origin_y) =>
        PlanLayoutCalculator.CalculateZoomedOffsets(
            horizontal_offset,
            vertical_offset,
            anchor.X,
            anchor.Y,
            previous_zoom,
            _view_model.PlanZoom,
            previous_origin_x + PlanCanvas.Margin.Left,
            previous_origin_y + PlanCanvas.Margin.Top,
            _view_model.PlanOriginX + PlanCanvas.Margin.Left,
            _view_model.PlanOriginY + PlanCanvas.Margin.Top);

    /// <summary>
    /// Mantiene el desplazamiento dentro del contenido: sin espacio vacío al
    /// alejar el zoom y sin dejar figuras cortadas en los bordes.
    /// </summary>
    private void ClampPlanOffsets()
    {
        PlanScrollViewer.UpdateLayout();
        var (horizontal_offset, vertical_offset) = PlanViewportCalculator.ClampOffsets(
            PlanScrollViewer.HorizontalOffset,
            PlanScrollViewer.VerticalOffset,
            PlanScrollViewer.ExtentWidth,
            PlanScrollViewer.ExtentHeight,
            PlanScrollViewer.ViewportWidth,
            PlanScrollViewer.ViewportHeight);
        PlanScrollViewer.ScrollToHorizontalOffset(horizontal_offset);
        PlanScrollViewer.ScrollToVerticalOffset(vertical_offset);
    }

    private void ReloadScene3D()
    {
        if (_view_model.Scene3DViewedSpaceId is not Guid viewed_space_id)
        {
            return;
        }

        SceneView.Load(
            _view_model.Scene3DLayout,
            viewed_space_id,
            _view_model.Scene3DHighlightSpaceId,
            _view_model.Scene3DItemCounts,
            _view_model.Scene3DSelectedSpaceId);
    }

    private async void OnScene3DSpaceSelected(Guid? space_id)
    {
        await _view_model.SelectSharedSpaceAsync(space_id);
    }

    private Task<bool> OnScene3DSpaceTransformCommitted(Scene3DSpaceTransform transform) =>
        _view_model.UpdateScene3DSpaceAsync(transform);

    private async void OnScene3DSpaceActionRequested(Scene3DSpaceAction action, Guid space_id)
    {
        switch (action)
        {
            case Scene3DSpaceAction.AddItem:
                await _view_model.AddItemToSpaceAsync(space_id);
                break;
            case Scene3DSpaceAction.AddSubspace:
                await _view_model.AddSubspaceToSpaceAsync(space_id);
                break;
            case Scene3DSpaceAction.Edit:
                await _view_model.EditSpaceByIdAsync(space_id);
                break;
            case Scene3DSpaceAction.Duplicate:
                await _view_model.DuplicateSpaceAsync(space_id);
                break;
            case Scene3DSpaceAction.Delete:
                await _view_model.DeleteSpaceByIdAsync(space_id);
                break;
        }
    }

    private async void OnScene3DEditorMouseUp(object sender, MouseButtonEventArgs e) =>
        await CommitScene3DEditorTransformAsync();

    private async void OnScene3DEditorKeyUp(object sender, KeyEventArgs e) =>
        await CommitScene3DEditorTransformAsync();

    /// <summary>
    /// Enter aplica el valor escrito al instante y lo guarda; Escape descarta
    /// lo escrito y vuelve a mostrar el valor actual.
    /// </summary>
    private async void OnScene3DEditorTextKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox text_box)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            text_box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            text_box.SelectAll();
            e.Handled = true;
            return;
        }

        if (e.Key is not (Key.Enter or Key.Return))
        {
            return;
        }

        e.Handled = true;
        await ApplyScene3DEditorTextAsync(text_box);
        text_box.SelectAll();
    }

    /// <summary>
    /// Al salir del campo se pasa el texto al modelo antes de guardar. Antes
    /// el guardado se pedía cuando el enlace todavía no se había actualizado:
    /// no se guardaba nada y el valor escrito volvía al anterior al recargar.
    /// </summary>
    private async void OnScene3DEditorTextLostKeyboardFocus(
        object sender,
        KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox text_box)
        {
            await ApplyScene3DEditorTextAsync(text_box);
        }
    }

    private async Task ApplyScene3DEditorTextAsync(TextBox text_box)
    {
        var binding = text_box.GetBindingExpression(TextBox.TextProperty);
        if (NumericInputFilter.TryParse(text_box.Text, out _))
        {
            binding?.UpdateSource();
        }

        // El modelo puede ajustar el valor (mínimos, proporciones o giro); el
        // campo muestra siempre el valor que realmente quedó.
        binding?.UpdateTarget();
        await CommitScene3DEditorTransformAsync();
    }

    private async Task CommitScene3DEditorTransformAsync()
    {
        if (!await SceneView.CommitSelectedEditorTransformAsync())
        {
            SceneView.RevertSelectedEditorTransform();
        }
    }

    private void OnTreeItemSelected(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is TreeViewItem item)
        {
            Dispatcher.BeginInvoke(() => item.BringIntoView(), DispatcherPriority.Loaded);
        }
    }

    private async void OnSearchSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SearchResultsList.SelectedItem is not SearchResultDto search_result)
        {
            return;
        }

        SearchResultsList.SelectedItem = null;
        await _view_model.SelectSearchResultAsync(search_result);
    }

    private void OnSearchPopupOpened(object sender, EventArgs e)
    {
        if (sender is not Popup { Child: not null } popup
            || PresentationSource.FromVisual(popup.Child) is not HwndSource source)
        {
            return;
        }

        // El Popup de WPF no siempre queda por encima de la ventana principal;
        // se fuerza a la primera posición del z-order para que los resultados sean visibles.
        SetWindowPos(
            source.Handle,
            new IntPtr(hwnd_topmost),
            0,
            0,
            0,
            0,
            swp_nomove | swp_nosize | swp_noactivate);
    }

    private void OnSearchPopupClosed(object sender, EventArgs e) => _view_model.CloseSearchPanel();

    private void OnWindowDeactivated(object? sender, EventArgs e) => _view_model.CloseSearchPanel();

    private async void OnSpaceLotDoubleClick(object sender, MouseButtonEventArgs e)
    {
        await _view_model.OpenSpaceLotItemCommand.ExecuteAsync();
    }

    private async void OnPlanSpaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PlanSpaceViewModel plan_space } element)
        {
            return;
        }

        if (_is_plan_panning)
        {
            e.Handled = true;
            return;
        }

        // Con una herramienta de figura activa el clic debe llegar al lienzo
        // para empezar a dibujar, aunque caiga sobre un espacio existente.
        if (_view_model.ActivePlanTool.TryGetShapeKind(out _))
        {
            return;
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Door)
        {
            var door_pointer = e.GetPosition(PlanCanvas);
            await _view_model.PlaceDoorAtAsync(door_pointer.X, door_pointer.Y);
            e.Handled = true;
            return;
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Opening)
        {
            var opening_pointer = e.GetPosition(PlanCanvas);
            await _view_model.PlaceWallOpeningAtAsync(opening_pointer.X, opening_pointer.Y);
            e.Handled = true;
            return;
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Wall)
        {
            var wall_pointer = e.GetPosition(PlanCanvas);
            await _view_model.PlaceWallAtAsync(wall_pointer.X, wall_pointer.Y, IsPlanMagnetismEnabled());
            e.Handled = true;
            return;
        }

        _view_model.ClearSelectedPlanWall();

        if (e.ClickCount >= 2)
        {
            EndPlanDrag(element);
            await _view_model.OpenPlanSpaceCommand.ExecuteAsync(plan_space);
            CenterPlanSpace(plan_space);
            e.Handled = true;
            return;
        }

        var additive = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        if (!additive)
        {
            plan_space = _view_model.ResolvePlanClickTarget(plan_space);
        }

        var keep_group = plan_space.IsSelected
            && _view_model.PlanSpaces.Count(candidate => candidate.IsSelected) > 1;
        if (keep_group && !additive)
        {
            _view_model.ActivateSelectedPlanSpace(plan_space);
        }
        else
        {
            _view_model.SelectPlanSpace(plan_space, additive);
        }

        // Los espacios fuera del foco se pueden seleccionar y recibir doble
        // clic para cambiar de enfoque, pero no se arrastran.
        if (!plan_space.IsInteractive)
        {
            _plan_drag_space = null;
            _view_model.ClearPlanReparentTarget();
            e.Handled = true;
            // Sin arrastre no hay MouseUp que cargue el contenido: se carga aquí
            // para que el detalle aparezca con el primer clic.
            await _view_model.RefreshPlanSelectionContentsAsync();
            return;
        }

        _plan_drag_space = plan_space;
        _plan_drag_origin_pixels = e.GetPosition(PlanCanvas);
        _plan_drag_origin_x = plan_space.PositionX;
        _plan_drag_origin_z = plan_space.PositionZ;
        _plan_drag_element = element;
        _plan_drag_has_moved = false;
        _view_model.ClearPlanReparentTarget();
        e.Handled = true;
    }

    private async void OnPlanCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Door)
        {
            var door_pointer = e.GetPosition(PlanCanvas);
            await _view_model.PlaceDoorAtAsync(door_pointer.X, door_pointer.Y);
            e.Handled = true;
            return;
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Opening)
        {
            var opening_pointer = e.GetPosition(PlanCanvas);
            await _view_model.PlaceWallOpeningAtAsync(opening_pointer.X, opening_pointer.Y);
            e.Handled = true;
            return;
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Wall)
        {
            var wall_pointer = e.GetPosition(PlanCanvas);
            await _view_model.PlaceWallAtAsync(wall_pointer.X, wall_pointer.Y, IsPlanMagnetismEnabled());
            e.Handled = true;
            return;
        }

        if (_view_model.ActivePlanTool.TryGetShapeKind(out var shape_kind))
        {
            var pointer = e.GetPosition(PlanCanvas);
            if (shape_kind == SpaceShapeKind.Polygon)
            {
                if (e.ClickCount >= 2)
                {
                    await _view_model.CompletePolygonDraftAsync();
                }
                else
                {
                    await _view_model.AddPolygonDraftPointAtAsync(pointer.X, pointer.Y);
                }
            }
            else if (_view_model.IsSpaceDraftActive)
            {
                // Segundo clic: fija la esquina opuesta y abre el editor para
                // poner el nombre de la habitación.
                ResetSpaceDraftDrag();
                await _view_model.CompleteSpaceDraftAtAsync(pointer.X, pointer.Y);
            }
            else
            {
                // Primer clic: solo se marca la esquina. El tamaño se define
                // arrastrando o con un segundo clic.
                _view_model.BeginSpaceDraftAt(pointer.X, pointer.Y, shape_kind);
                _space_draft_press_position = pointer;
                _is_space_draft_dragging = false;
            }

            e.Handled = true;
            return;
        }

        _is_plan_selecting = true;
        _plan_selection_origin = e.GetPosition(PlanCanvas);
        PlanSelectionRectangle.Visibility = Visibility.Visible;
        UpdatePlanSelectionRectangle(_plan_selection_origin);
        PlanCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnPlanWallMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_view_model.ActivePlanTool != PlanToolKind.Select
            || sender is not FrameworkElement { DataContext: PlanWallLine wall })
        {
            return;
        }

        _view_model.SelectPlanWall(wall.WallIndex);
        e.Handled = true;
    }

    private void OnPlanWallHandleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_view_model.ActivePlanTool != PlanToolKind.Select
            || sender is not FrameworkElement { DataContext: PlanWallHandle handle })
        {
            return;
        }

        _view_model.BeginPlanWallEndpointEdit(handle.WallIndex, handle.IsStart);
        _plan_wall_endpoint_edit = (handle.WallIndex, handle.IsStart);
        _plan_wall_endpoint_press_position = e.GetPosition(PlanCanvas);
        _plan_wall_endpoint_has_moved = false;
        PlanCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void CenterPlanSpace(PlanSpaceViewModel plan_space)
    {
        PlanCanvas.UpdateLayout();
        PlanScrollViewer.UpdateLayout();
        var center_x = PlanCanvas.Margin.Left + plan_space.Left + (plan_space.Width / 2);
        var center_y = PlanCanvas.Margin.Top + plan_space.Top + (plan_space.Height / 2);
        PlanScrollViewer.ScrollToHorizontalOffset(
            Math.Max(0, center_x - (PlanScrollViewer.ViewportWidth / 2)));
        PlanScrollViewer.ScrollToVerticalOffset(
            Math.Max(0, center_y - (PlanScrollViewer.ViewportHeight / 2)));
    }

    private void OnPlanCanvasMouseMove(object sender, MouseEventArgs e)
    {
        if (_is_plan_panning)
        {
            e.Handled = true;
            return;
        }

        if (_plan_wall_endpoint_edit.HasValue
            && e.LeftButton == MouseButtonState.Pressed)
        {
            var position = e.GetPosition(PlanCanvas);
            var delta = position - _plan_wall_endpoint_press_position;
            if (!_plan_wall_endpoint_has_moved
                && (Math.Abs(delta.X) >= plan_drag_threshold_pixels
                    || Math.Abs(delta.Y) >= plan_drag_threshold_pixels))
            {
                _plan_wall_endpoint_has_moved = true;
            }

            if (_plan_wall_endpoint_has_moved)
            {
                _view_model.PreviewPlanWallEndpoint(position.X, position.Y);
            }

            e.Handled = true;
            return;
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Door)
        {
            var door_pointer = e.GetPosition(PlanCanvas);
            _view_model.PreviewDoorPlacementAt(door_pointer.X, door_pointer.Y);
            e.Handled = true;
            return;
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Opening)
        {
            var opening_pointer = e.GetPosition(PlanCanvas);
            _view_model.PreviewWallOpeningAt(opening_pointer.X, opening_pointer.Y);
            e.Handled = true;
            return;
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Wall)
        {
            var wall_pointer = e.GetPosition(PlanCanvas);
            _view_model.PreviewWallAt(wall_pointer.X, wall_pointer.Y, IsPlanMagnetismEnabled());
            e.Handled = true;
            return;
        }

        if (_view_model.IsSpaceDraftActive)
        {
            var draft_pointer = e.GetPosition(PlanCanvas);
            _view_model.UpdateSpaceDraftAt(draft_pointer.X, draft_pointer.Y);
            if (e.LeftButton == MouseButtonState.Pressed
                && !_is_space_draft_dragging)
            {
                var offset_x = Math.Abs(draft_pointer.X - _space_draft_press_position.X);
                var offset_y = Math.Abs(draft_pointer.Y - _space_draft_press_position.Y);
                if (offset_x >= plan_drag_threshold_pixels
                    || offset_y >= plan_drag_threshold_pixels)
                {
                    // Arrastrar define el tamaño y captura el mouse para que
                    // soltar fuera del lienzo también cierre la figura.
                    _is_space_draft_dragging = true;
                    PlanCanvas.CaptureMouse();
                }
            }

            e.Handled = true;
            return;
        }

        if (!_is_plan_selecting || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(PlanCanvas);
        UpdatePlanSelectionRectangle(current);
        e.Handled = true;
    }

    private async void OnPlanCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_plan_drag_space is not null
            && !_plan_drag_has_moved
            && e.ChangedButton == MouseButton.Left)
        {
            EndPlanDrag(null);
            return;
        }

        if (_plan_wall_endpoint_edit.HasValue && e.ChangedButton == MouseButton.Left)
        {
            var has_moved = _plan_wall_endpoint_has_moved;
            _plan_wall_endpoint_edit = null;
            _plan_wall_endpoint_has_moved = false;
            if (PlanCanvas.IsMouseCaptured)
            {
                PlanCanvas.ReleaseMouseCapture();
            }

            if (has_moved)
            {
                await _view_model.CommitPlanWallEndpointEditAsync();
            }
            else
            {
                _view_model.CancelPlanWallEndpointEdit();
            }

            e.Handled = true;
            return;
        }

        if (_view_model.IsSpaceDraftActive
            && e.ChangedButton == MouseButton.Left
            && _view_model.ActivePlanTool is PlanToolKind.Rectangle or PlanToolKind.Ellipse)
        {
            if (_is_space_draft_dragging)
            {
                // Se soltó después de arrastrar: la figura queda definida.
                var draft_pointer = e.GetPosition(PlanCanvas);
                ResetSpaceDraftDrag();
                await _view_model.CompleteSpaceDraftAtAsync(draft_pointer.X, draft_pointer.Y);
            }

            // Sin arrastre, el borrador espera el segundo clic.
            e.Handled = true;
            return;
        }

        if (!_is_plan_selecting || e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        var current = e.GetPosition(PlanCanvas);
        var selection_rect = CreatePlanSelectionRect(current);
        var additive = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        _is_plan_selecting = false;
        PlanSelectionRectangle.Visibility = Visibility.Collapsed;
        if (PlanCanvas.IsMouseCaptured)
        {
            PlanCanvas.ReleaseMouseCapture();
        }

        if (selection_rect.Width >= plan_drag_threshold_pixels
            || selection_rect.Height >= plan_drag_threshold_pixels)
        {
            _view_model.SelectPlanSpacesInRect(selection_rect, additive);
        }
        else if (!additive)
        {
            _view_model.SelectPlanSpace(null);
            _view_model.ClearSelectedPlanWall();
        }

        await _view_model.RefreshPlanSelectionContentsAsync();
        e.Handled = true;
    }

    private void OnPlanCanvasMouseLeave(object sender, MouseEventArgs e)
    {
        if (_view_model.ActivePlanTool == PlanToolKind.Door)
        {
            _view_model.ClearDoorPlacementPreview();
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Opening)
        {
            _view_model.ClearWallOpeningPreview();
        }

        if (_view_model.ActivePlanTool == PlanToolKind.Wall)
        {
            _view_model.ClearWallPlacementPreview();
        }

        if (_view_model.IsSpaceDraftActive
            && _view_model.ActivePlanTool is PlanToolKind.Rectangle or PlanToolKind.Ellipse
            && e.LeftButton == MouseButtonState.Released)
        {
            ResetSpaceDraftDrag();
            _view_model.CancelSpaceDraft();
        }
    }

    /// <summary>
    /// Termina el arrastre del borrador y libera el mouse. El borrador sigue
    /// activo si se estaba definiendo con dos clics.
    /// </summary>
    private void ResetSpaceDraftDrag()
    {
        _is_space_draft_dragging = false;
        if (PlanCanvas.IsMouseCaptured)
        {
            PlanCanvas.ReleaseMouseCapture();
        }
    }

    private void UpdatePlanSelectionRectangle(Point current) =>
        PlaceSelectionRectangle(PlanSelectionRectangle, CreatePlanSelectionRect(current));

    /// <summary>
    /// Ubica el recuadro de selección en la grilla del plano. Es hijo de una
    /// <see cref="Grid"/>, no de un <see cref="Canvas"/>: <c>Canvas.Left</c> no
    /// tenía efecto y el recuadro quedaba centrado en lugar de partir del clic.
    /// </summary>
    public static void PlaceSelectionRectangle(FrameworkElement rectangle, Rect selection_rect)
    {
        rectangle.HorizontalAlignment = HorizontalAlignment.Left;
        rectangle.VerticalAlignment = VerticalAlignment.Top;
        rectangle.Margin = new Thickness(selection_rect.Left, selection_rect.Top, 0, 0);
        rectangle.Width = selection_rect.Width;
        rectangle.Height = selection_rect.Height;
    }

    private Rect CreatePlanSelectionRect(Point current) =>
        new(
            Math.Min(_plan_selection_origin.X, current.X),
            Math.Min(_plan_selection_origin.Y, current.Y),
            Math.Abs(current.X - _plan_selection_origin.X),
            Math.Abs(current.Y - _plan_selection_origin.Y));

    private void OnPlanCanvasRightButtonDown(object sender, MouseButtonEventArgs e) =>
        // Guarda el punto del plano donde se abrirá el editor para crear un
        // espacio justo debajo del cursor.
        _plan_context_position = e.GetPosition(PlanCanvas);

    /// <summary>Abre el menú de capas debajo del botón con un clic normal.</summary>
    private void OnPlanLayersClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private async void OnPlanEditSpaceClick(object sender, RoutedEventArgs e)
    {
        if (GetPlanSpaceFromContext(sender) is { } plan_space)
        {
            await _view_model.EditPlanSpaceAsync(plan_space);
        }
    }

    private async void OnPlanAddSubspaceClick(object sender, RoutedEventArgs e)
    {
        if (GetPlanSpaceFromContext(sender) is { } plan_space)
        {
            await _view_model.AddSubspaceToPlanSpaceAsync(plan_space);
        }
    }

    private async void OnPlanAddItemClick(object sender, RoutedEventArgs e)
    {
        if (GetPlanSpaceFromContext(sender) is { } plan_space)
        {
            await _view_model.AddItemToPlanSpaceAsync(plan_space);
        }
    }

    private async void OnPlanDuplicateSpaceClick(object sender, RoutedEventArgs e)
    {
        if (GetPlanSpaceFromContext(sender) is { } plan_space)
        {
            await _view_model.DuplicatePlanSpaceAsync(plan_space);
        }
    }

    private async void OnPlanDeleteSpaceClick(object sender, RoutedEventArgs e)
    {
        if (GetPlanSpaceFromContext(sender) is { } plan_space)
        {
            await _view_model.DeletePlanSpaceAsync(plan_space);
        }
    }

    private static PlanSpaceViewModel? GetPlanSpaceFromContext(object sender)
    {
        if (sender is FrameworkElement { DataContext: PlanSpaceViewModel plan_space })
        {
            return plan_space;
        }

        if (sender is MenuItem { Parent: ContextMenu { PlacementTarget: FrameworkElement target } })
        {
            return target.DataContext as PlanSpaceViewModel;
        }

        return null;
    }

    private async void OnPlanAddSpaceClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string tag }
            || !Enum.TryParse<SpaceShapeKind>(tag, out var shape_kind))
        {
            return;
        }

        await AddPlanSpaceAtPointAsync(_plan_context_position, shape_kind);
    }

    /// <summary>
    /// Crea un espacio en el punto del lienzo donde se hizo clic. El punto se
    /// convierte a centímetros descontando el origen del lienzo.
    /// </summary>
    private async Task AddPlanSpaceAtPointAsync(Point position, SpaceShapeKind shape_kind)
    {
        var scale = _view_model.PlanPixelScale;
        if (scale <= 0)
        {
            return;
        }

        var position_x = PlanLayoutCalculator.ToCentimeters(
            position.X,
            scale,
            _view_model.PlanOriginX);
        var position_z = PlanLayoutCalculator.ToCentimeters(
            position.Y,
            scale,
            _view_model.PlanOriginY);

        await _view_model.AddPlanSpaceAtAsync(position_x, position_z, shape_kind);
    }

    private async void OnPlanSpaceMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left
            || _plan_drag_space is not { } plan_space)
        {
            return;
        }

        var has_moved = _plan_drag_has_moved;
        var pointer = e.GetPosition(PlanCanvas);
        var reparent_target = has_moved
            ? _view_model.FindPlanReparentTarget(plan_space, pointer.X, pointer.Y)
            : null;
        _view_model.ClearPlanReparentTarget();
        EndPlanDrag(sender as FrameworkElement);

        if (has_moved && reparent_target is not null)
        {
            await _view_model.MovePlanSpaceToParentAsync(plan_space, reparent_target);
        }
        else if (has_moved)
        {
            await _view_model.MovePlanSpacesAsync(plan_space);
        }

        await _view_model.RefreshPlanSelectionContentsAsync();
        e.Handled = true;
    }

    private void OnPlanSpaceLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_plan_drag_space is null)
        {
            return;
        }

        // Si se pierde la captura sin soltar (Alt+Tab, por ejemplo), se cancela
        // el movimiento y el espacio vuelve a su última posición guardada.
        _view_model.ClearPlanReparentTarget();
        _view_model.RevertPlanSpaceGroup(_plan_drag_space);
        EndPlanDrag(sender as FrameworkElement);
    }

    private void EndPlanDrag(FrameworkElement? element)
    {
        _plan_drag_space = null;
        _plan_drag_element = null;
        _plan_drag_has_moved = false;

        if (element is null)
        {
            return;
        }

        element.Cursor = Cursors.Hand;
        if (element.IsMouseCaptured)
        {
            element.ReleaseMouseCapture();
        }
    }

    private void OnPlanResizeHandleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PlanSpaceViewModel plan_space } element)
        {
            return;
        }

        _view_model.SelectPlanSpace(plan_space);
        _plan_transform_has_moved = false;

        var handle = element.Tag as string ?? string.Empty;
        if (handle == "Rotate")
        {
            _plan_rotate_space = plan_space;
            _plan_rotate_center = new Point(
                plan_space.Left + (plan_space.Width / 2),
                plan_space.Top + (plan_space.Height / 2));
            var pointer = e.GetPosition(PlanCanvas);
            _plan_rotate_start_angle = PlanTransformCalculator.AngleDegrees(
                _plan_rotate_center.X,
                _plan_rotate_center.Y,
                pointer.X,
                pointer.Y);
            _plan_rotate_start_degrees = plan_space.RotationYDegrees;
        }
        else
        {
            _plan_resize_space = plan_space;
            _plan_resize_handle = handle;
            _plan_resize_origin_pixels = e.GetPosition(PlanCanvas);
            _plan_resize_start = new PlanResizeStart(
                plan_space.PositionX,
                plan_space.PositionZ,
                plan_space.WidthCentimeters,
                plan_space.DepthCentimeters,
                plan_space.RotationYDegrees);
        }

        element.CaptureMouse();
        e.Handled = true;
    }

    private void OnPlanHandleMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (_plan_resize_space is { } resize_space)
        {
            var position = e.GetPosition(PlanCanvas);
            var delta = position - _plan_resize_origin_pixels;
            if (!_plan_transform_has_moved
                && Math.Abs(delta.X) < plan_drag_threshold_pixels
                && Math.Abs(delta.Y) < plan_drag_threshold_pixels)
            {
                return;
            }

            _plan_transform_has_moved = true;
            var snap_to_grid = (Keyboard.Modifiers & ModifierKeys.Alt) == 0;
            var result = PlanTransformCalculator.CalculateResize(
                _plan_resize_start.PositionX,
                _plan_resize_start.PositionZ,
                _plan_resize_start.Width,
                _plan_resize_start.Depth,
                _plan_resize_start.RotationYDegrees,
                _plan_resize_handle,
                delta.X,
                delta.Y,
                _view_model.PlanPixelScale,
                _view_model.PlanGridStepCentimeters,
                snap_to_grid);

            resize_space.ApplyResize(
                result.PositionX,
                result.PositionZ,
                result.Width,
                result.Depth);
            _view_model.EnsurePlanCanvasFits();
            e.Handled = true;
            return;
        }

        if (_plan_rotate_space is { } rotate_space)
        {
            var pointer = e.GetPosition(PlanCanvas);
            var current_angle = PlanTransformCalculator.AngleDegrees(
                _plan_rotate_center.X,
                _plan_rotate_center.Y,
                pointer.X,
                pointer.Y);
            if (!_plan_transform_has_moved
                && Math.Abs(current_angle - _plan_rotate_start_angle) < 1)
            {
                return;
            }

            _plan_transform_has_moved = true;
            rotate_space.ApplyRotation(PlanTransformCalculator.CalculateRotation(
                _plan_rotate_start_degrees,
                _plan_rotate_start_angle,
                current_angle));
            e.Handled = true;
        }
    }

    private async void OnPlanHandleMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        if (_plan_resize_space is { } resize_space)
        {
            var has_moved = _plan_transform_has_moved;
            EndPlanHandleDrag(sender as FrameworkElement);

            if (has_moved)
            {
                await _view_model.ResizePlanSpaceAsync(
                    resize_space,
                    resize_space.PositionX,
                    resize_space.PositionZ,
                    resize_space.WidthCentimeters,
                    resize_space.DepthCentimeters);
            }

            await _view_model.RefreshPlanSelectionContentsAsync();
            e.Handled = true;
            return;
        }

        if (_plan_rotate_space is { } rotate_space)
        {
            var has_moved = _plan_transform_has_moved;
            EndPlanHandleDrag(sender as FrameworkElement);

            if (has_moved)
            {
                await _view_model.RotatePlanSpaceAsync(rotate_space, rotate_space.RotationYDegrees);
            }

            await _view_model.RefreshPlanSelectionContentsAsync();
            e.Handled = true;
        }
    }

    private void OnPlanHandleLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_plan_resize_space is null && _plan_rotate_space is null)
        {
            return;
        }

        if (_plan_transform_has_moved)
        {
            _plan_resize_space?.RevertLayout();
            _plan_rotate_space?.RevertLayout();
        }

        EndPlanHandleDrag(sender as FrameworkElement);
    }

    private void EndPlanHandleDrag(FrameworkElement? element)
    {
        _plan_resize_space = null;
        _plan_resize_handle = string.Empty;
        _plan_rotate_space = null;
        _plan_transform_has_moved = false;

        if (element is not null && element.IsMouseCaptured)
        {
            element.ReleaseMouseCapture();
        }
    }

    private void OnSearchResultGripMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left
            || sender is not FrameworkElement { DataContext: SearchResultDto search_result } element)
        {
            return;
        }

        // No se selecciona todavía: si el resultado se eligiera al presionar,
        // el panel de búsqueda se cerraría antes de poder arrastrar al plano.
        // Al soltar sin moverse cuenta como un clic normal.
        e.Handled = true;
        _search_drag_candidate = search_result;
        _item_drag_origin = e.GetPosition(this);
        element.CaptureMouse();
    }

    private void OnSearchResultGripMouseMove(object sender, MouseEventArgs e)
    {
        if (_search_drag_candidate is not { } search_result
            || e.LeftButton != MouseButtonState.Pressed
            || sender is not FrameworkElement element)
        {
            return;
        }

        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _item_drag_origin.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _item_drag_origin.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _search_drag_candidate = null;
        element.ReleaseMouseCapture();
        StartItemDrag(element, search_result.ItemId, search_result.Name);
    }

    private async void OnSearchResultGripMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_search_drag_candidate is not { } search_result)
        {
            return;
        }

        _search_drag_candidate = null;
        (sender as FrameworkElement)?.ReleaseMouseCapture();
        e.Handled = true;
        await _view_model.SelectSearchResultAsync(search_result);
    }

    private void OnItemDragPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _item_drag_payload = null;
        if (FindDataContext<SpaceLotRowViewModel>(e.OriginalSource as DependencyObject) is not { } lot)
        {
            return;
        }

        _item_drag_payload = new PlanItemDragData(lot.ItemId, lot.ItemName);
        _item_drag_origin = e.GetPosition(this);
    }

    private void OnItemDragPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_item_drag_payload is not { } payload || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _item_drag_origin.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _item_drag_origin.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _item_drag_payload = null;
        StartItemDrag((DependencyObject)sender, payload.ItemId, payload.ItemName);
    }

    private void OnItemDragPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) =>
        _item_drag_payload = null;

    private void StartItemDrag(DependencyObject drag_source, Guid item_id, string item_name)
    {
        var data = new DataObject(PlanItemDragData.Format, new PlanItemDragData(item_id, item_name));
        try
        {
            DragDrop.DoDragDrop(drag_source, data, DragDropEffects.Move);
        }
        finally
        {
            ClearPlanDropTargets();
        }
    }

    private static T? FindDataContext<T>(DependencyObject? source)
        where T : class
    {
        while (source is not null)
        {
            if (source is FrameworkElement { DataContext: T data })
            {
                return data;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return null;
    }

    private void OnPlanSpaceDragEnter(object sender, DragEventArgs e) => UpdatePlanDropTarget(sender, e);

    private void OnPlanSpaceDragOver(object sender, DragEventArgs e) => UpdatePlanDropTarget(sender, e);

    private static void UpdatePlanDropTarget(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PlanSpaceViewModel plan_space })
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var can_drop = plan_space.AcceptsItems && PlanItemDragData.TryGet(e.Data, out _);
        plan_space.IsDropTarget = can_drop;
        e.Effects = can_drop ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnPlanSpaceDragLeave(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PlanSpaceViewModel plan_space } element
            && element.IsMouseOver is false)
        {
            plan_space.IsDropTarget = false;
        }
    }

    private async void OnPlanSpaceDrop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PlanSpaceViewModel plan_space }
            || !PlanItemDragData.TryGet(e.Data, out var payload))
        {
            return;
        }

        plan_space.IsDropTarget = false;
        e.Handled = true;
        await _view_model.MoveItemToPlanSpaceAsync(plan_space, payload.ItemId);
    }

    private async void OnContentRowSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ContentTable.SelectedItem is SpaceContentRowViewModel row)
        {
            await _view_model.SelectContentRowAsync(row);
        }
    }

    /// <summary>Doble clic en un encabezado o su divisor: ajusta la columna al contenido.</summary>
    private void OnContentTablePreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2
            && GridViewColumnFit.TryFitFromDoubleClick(ContentTable, e.OriginalSource as DependencyObject))
        {
            e.Handled = true;
        }
    }

    private void OnContentTableColumnDragCompleted(object sender, DragCompletedEventArgs e) =>
        GridViewColumnFit.EnforceMinimumWidth(e.OriginalSource as DependencyObject);

    private void OnContentTableDragOver(object sender, DragEventArgs e)
    {
        e.Effects = PlanItemDragData.TryGet(e.Data, out _)
            ? DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnContentTableDrop(object sender, DragEventArgs e)
    {
        if (!PlanItemDragData.TryGet(e.Data, out var payload))
        {
            return;
        }

        e.Handled = true;
        await _view_model.MoveItemToContentSpaceAsync(payload.ItemId);
    }

    private void ClearPlanDropTargets()
    {
        foreach (var plan_space in _view_model.PlanSpaces)
        {
            plan_space.IsDropTarget = false;
        }
    }

    private void OnPlanMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
        {
            return;
        }

        // El zoom se ancla al cursor: el punto del plano bajo el puntero se
        // mantiene en el mismo lugar de la pantalla.
        ApplyPlanZoomAt(
            e.Delta > 0 ? 1.15 : 1.0 / 1.15,
            e.GetPosition(PlanScrollViewer));
        e.Handled = true;
    }

    /// <summary>
    /// Aplica un factor de zoom manteniendo fijo el punto indicado del
    /// viewport. El origen del lienzo puede cambiar si hay figuras giradas.
    /// </summary>
    private void ApplyPlanZoomAt(double factor, Point anchor)
    {
        var previous_zoom = _view_model.PlanZoom;
        var previous_origin_x = _view_model.PlanOriginX;
        var previous_origin_y = _view_model.PlanOriginY;
        _is_plan_zoom_anchored = true;
        try
        {
            _view_model.PlanZoom = previous_zoom * factor;
        }
        finally
        {
            _is_plan_zoom_anchored = false;
        }

        if (_view_model.PlanZoom == previous_zoom)
        {
            return;
        }

        var (horizontal_offset, vertical_offset) = CalculatePlanZoomOffsets(
            PlanScrollViewer.HorizontalOffset,
            PlanScrollViewer.VerticalOffset,
            anchor,
            previous_zoom,
            previous_origin_x,
            previous_origin_y);
        PlanCanvas.UpdateLayout();
        PlanScrollViewer.ScrollToHorizontalOffset(horizontal_offset);
        PlanScrollViewer.ScrollToVerticalOffset(vertical_offset);
    }

    private void OnPlanFitClick(object sender, RoutedEventArgs e) => FitPlanToViewport();

    private void FitPlanToViewport()
    {
        PlanScrollViewer.UpdateLayout();
        _view_model.FitPlanToViewport(
            PlanScrollViewer.ViewportWidth,
            PlanScrollViewer.ViewportHeight);
        ScrollPlanToHome();
    }

    private void PanPlan(PlanPanDirection direction, bool fast)
    {
        var (horizontal_delta, vertical_delta) = PlanViewportCalculator.CalculatePanDelta(
            direction,
            fast);
        var (horizontal_offset, vertical_offset) = PlanViewportCalculator.ClampOffsets(
            PlanScrollViewer.HorizontalOffset + horizontal_delta,
            PlanScrollViewer.VerticalOffset + vertical_delta,
            PlanScrollViewer.ExtentWidth,
            PlanScrollViewer.ExtentHeight,
            PlanScrollViewer.ViewportWidth,
            PlanScrollViewer.ViewportHeight);
        PlanScrollViewer.ScrollToHorizontalOffset(horizontal_offset);
        PlanScrollViewer.ScrollToVerticalOffset(vertical_offset);
    }

    /// <summary>Los imanes del plano se apagan mientras se mantiene <c>Alt</c>.</summary>
    private static bool IsPlanMagnetismEnabled() =>
        (Keyboard.Modifiers & ModifierKeys.Alt) == 0;

    private void UpdatePlanCursor() =>
        PlanCanvas.Cursor = _view_model.ActivePlanTool.TryGetShapeKind(out _)
            || _view_model.ActivePlanTool == PlanToolKind.Door
            || _view_model.ActivePlanTool == PlanToolKind.Opening
            || _view_model.ActivePlanTool == PlanToolKind.Wall
                ? Cursors.Cross
                : Cursors.Arrow;

    private static bool TryGetPanDirection(Key key, out PlanPanDirection direction)
    {
        switch (key)
        {
            case Key.A:
                direction = PlanPanDirection.Left;
                return true;
            case Key.D:
                direction = PlanPanDirection.Right;
                return true;
            case Key.W:
                direction = PlanPanDirection.Up;
                return true;
            case Key.S:
                direction = PlanPanDirection.Down;
                return true;
            default:
                direction = PlanPanDirection.Left;
                return false;
        }
    }

    private void OnPlanPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        var pan_requested = e.ChangedButton == MouseButton.Middle
            || (e.ChangedButton == MouseButton.Left && Keyboard.IsKeyDown(Key.Space));
        if (!pan_requested)
        {
            return;
        }

        _is_plan_panning = true;
        _plan_pan_origin = e.GetPosition(PlanScrollViewer);
        PlanScrollViewer.Cursor = Cursors.SizeAll;
        PlanScrollViewer.CaptureMouse();
        e.Handled = true;
    }

    private void OnPlanPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_is_plan_panning)
        {
            var position = e.GetPosition(PlanScrollViewer);
            var delta = position - _plan_pan_origin;
            _plan_pan_origin = position;
            PlanScrollViewer.ScrollToHorizontalOffset(PlanScrollViewer.HorizontalOffset - delta.X);
            PlanScrollViewer.ScrollToVerticalOffset(PlanScrollViewer.VerticalOffset - delta.Y);
            e.Handled = true;
            return;
        }

        if (_plan_drag_space is not null
            && e.LeftButton == MouseButtonState.Pressed
            && TryMovePlanSpace(e.GetPosition(PlanCanvas)))
        {
            e.Handled = true;
        }
    }

    private bool TryMovePlanSpace(Point position)
    {
        if (_plan_drag_space is not { } plan_space)
        {
            return false;
        }

        var delta = position - _plan_drag_origin_pixels;
        if (!_plan_drag_has_moved
            && !PlanViewportCalculator.ShouldStartSpaceDrag(delta.X, delta.Y))
        {
            return false;
        }

        _plan_drag_has_moved = true;
        if (_plan_drag_element is { IsMouseCaptured: false } drag_element)
        {
            drag_element.CaptureMouse();
        }

        var snap_to_grid = (Keyboard.Modifiers & ModifierKeys.Alt) == 0;
        var (centimeters_x, centimeters_z) = PlanSnapCalculator.CalculateMove(
            _plan_drag_origin_x,
            _plan_drag_origin_z,
            delta.X,
            delta.Y,
            _view_model.PlanPixelScale,
            _view_model.PlanGridStepCentimeters,
            snap_to_grid);

        if (snap_to_grid)
        {
            (centimeters_x, centimeters_z) =
                _view_model.SnapPlanPosition(plan_space, centimeters_x, centimeters_z);
        }

        _view_model.MovePlanSpaceGroup(plan_space, centimeters_x, centimeters_z);
        _view_model.EnsurePlanCanvasFits();
        _view_model.SetPlanReparentTarget(
            _view_model.FindPlanReparentTarget(plan_space, position.X, position.Y));
        if (_plan_drag_element is { } captured_element)
        {
            captured_element.Cursor = Cursors.SizeAll;
        }

        return true;
    }

    private async void OnPlanPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_is_plan_panning)
        {
            EndPlanPan();
            e.Handled = true;
            return;
        }

        if (e.ChangedButton == MouseButton.Left
            && _plan_drag_space is not null
            && !_plan_drag_has_moved
            && _plan_drag_element?.IsMouseDirectlyOver != true)
        {
            EndPlanDrag(null);
            // Sin arrastre el MouseUp del espacio ya no hace nada: el detalle
            // del espacio elegido (por ejemplo, el mueble cuando el clic cayó
            // sobre uno de sus sub muebles) se carga acá para que se vea.
            await _view_model.RefreshPlanSelectionContentsAsync();
        }
    }

    private void OnPlanLostMouseCapture(object sender, MouseEventArgs e) => EndPlanPan();

    private void EndPlanPan()
    {
        if (!_is_plan_panning)
        {
            return;
        }

        _is_plan_panning = false;
        PlanScrollViewer.ClearValue(CursorProperty);
        if (PlanScrollViewer.IsMouseCaptured)
        {
            PlanScrollViewer.ReleaseMouseCapture();
        }
    }

    private void OnPhotoDragOver(object sender, DragEventArgs e)
    {
        e.Effects = _view_model.HasSelectedItem && e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnPhotoDrop(object sender, DragEventArgs e)
    {
        if (!_view_model.HasSelectedItem
            || e.Data.GetData(DataFormats.FileDrop) is not string[] files)
        {
            return;
        }

        var file_path = files.FirstOrDefault(File.Exists);
        if (file_path is null)
        {
            return;
        }

        e.Handled = true;
        await _view_model.AttachPhotoFromPathAsync(file_path);
    }

    private void OnPhotoClick(object sender, MouseButtonEventArgs e)
    {
        if (_view_model.ItemPhoto is not ImageSource image)
        {
            return;
        }

        var viewer = new PhotoViewerWindow(image)
        {
            Owner = this
        };
        viewer.ShowDialog();
        e.Handled = true;
    }

    private void OnWindowPreviewKeyUp(object sender, KeyEventArgs e)
    {
        // El movimiento continuo de la cámara 3D termina cuando se suelta la
        // tecla, aunque el foco no esté en el visor.
        if (SceneView.ReleaseKey(e.Key))
        {
            e.Handled = true;
        }
    }

    private async void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (TryClosePanelWithEscape(e))
        {
            e.Handled = true;
            return;
        }

        // Con un panel abierto, los atajos del plano no deben actuar sobre lo
        // que se escribe en él.
        if (PanelOverlay.Visibility == Visibility.Visible
            && e.OriginalSource is DependencyObject source
            && PanelDrawer.IsAncestorOf(source))
        {
            return;
        }

        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.N && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (_view_model.AddSpaceCommand.CanExecute(null))
            {
                _view_model.AddSpaceCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_view_model.AddItemCommand.CanExecute(null))
            {
                _view_model.AddItemCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        // Ctrl+Z y Ctrl+Y (o Ctrl+Mayús+Z) deshacen y rehacen el diseño del
        // plano; dentro de un cuadro de texto se deja el comportamiento nativo.
        if (IsTextInputFocused() is false
            && e.Key == Key.Z
            && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_view_model.UndoPlanCommand.CanExecute(null))
            {
                _view_model.UndoPlanCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        if (IsTextInputFocused() is false
            && ((e.Key == Key.Y && Keyboard.Modifiers == ModifierKeys.Control)
                || (e.Key == Key.Z
                    && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))))
        {
            if (_view_model.RedoPlanCommand.CanExecute(null))
            {
                _view_model.RedoPlanCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        if (IsTextInputFocused() is false
            && _view_model.IsPlan2DMode
            && _view_model.HasSelectedPlanWall
            && e.Key == Key.Delete)
        {
            await _view_model.DeleteSelectedPlanWallAsync();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F5)
        {
            if (_view_model.RefreshCommand.CanExecute(null))
            {
                _view_model.RefreshCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        // En 3D, WASD desplaza la cámara y Q/E la orbitan aunque el foco esté
        // en cualquier parte de la ventana y no solo en el visor.
        if (IsTextInputFocused() is false
            && _view_model.IsScene3DMode
            && (Keyboard.Modifiers == ModifierKeys.None
                || Keyboard.Modifiers == ModifierKeys.Shift)
            && SceneView.TryMoveWithKey(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }

        // WASD desplaza el plano y Q/E lo giran; Mayús acelera el paneo.
        // Solo en 2D y fuera de los cuadros de texto.
        if (IsTextInputFocused() is false
            && _view_model.IsPlan2DMode
            && (Keyboard.Modifiers == ModifierKeys.None
                || Keyboard.Modifiers == ModifierKeys.Shift))
        {
            if (TryGetPanDirection(e.Key, out var direction))
            {
                PanPlan(direction, Keyboard.Modifiers == ModifierKeys.Shift);
                e.Handled = true;
                return;
            }
        }

        if (IsTextInputFocused() is false
            && _view_model.IsPlan2DMode
            && Keyboard.Modifiers == (ModifierKeys.None | ModifierKeys.Shift)
            && e.Key == Key.P)
        {
            _view_model.ActivatePlanToolCommand.Execute("Door");
            e.Handled = true;
            return;
        }

        if (IsTextInputFocused() is false
            && _view_model.IsPlan2DMode
            && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (e.Key == Key.Q || e.Key == Key.E)
            {
                var rotate_command = e.Key == Key.E
                    ? _view_model.RotatePlanRightCommand
                    : _view_model.RotatePlanLeftCommand;
                if (rotate_command.CanExecute(null))
                {
                    rotate_command.Execute(null);
                }

                e.Handled = true;
                return;
            }

            if (e.Key == Key.F)
            {
                FitPlanToViewport();
                e.Handled = true;
                return;
            }

            var tool = e.Key switch
            {
                Key.V => "Select",
                Key.R => "Rectangle",
                Key.O => "Ellipse",
                Key.P => "Polygon",
                Key.M => "Wall",
                _ => null,
            };
            if (tool is not null)
            {
                _view_model.ActivatePlanToolCommand.Execute(tool);
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Escape)
        {
            if (_view_model.ActivePlanTool == PlanToolKind.Opening)
            {
                _view_model.CancelWallOpeningDraft();
                e.Handled = true;
                return;
            }

            if (_view_model.ActivePlanTool == PlanToolKind.Wall)
            {
                _view_model.CancelWallDraft();
                e.Handled = true;
                return;
            }

            if (_view_model.ActivePlanTool is PlanToolKind.Rectangle
                or PlanToolKind.Ellipse
                or PlanToolKind.Polygon)
            {
                _view_model.CancelSpaceDraft();
                e.Handled = true;
                return;
            }

            _view_model.ClearSearch();
            e.Handled = true;
        }
    }

    private static bool IsTextInputFocused() =>
        Keyboard.FocusedElement is TextBox or PasswordBox;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hwnd,
        IntPtr hwnd_insert_after,
        int x,
        int y,
        int width,
        int height,
        uint flags);
}
