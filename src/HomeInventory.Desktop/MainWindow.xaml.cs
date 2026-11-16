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
    private Point _plan_pan_origin;
    private PlanSpaceViewModel? _plan_drag_space;
    private Point _plan_drag_origin_pixels;
    private decimal _plan_drag_origin_x;
    private decimal _plan_drag_origin_z;
    private bool _plan_drag_has_moved;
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
        Loaded += OnLoaded;
    }

    /// <summary>
    /// Se dispara cuando el usuario cierra la ventana y la app queda en la
    /// bandeja. La primera vez sirve para avisar que el servidor sigue activo.
    /// </summary>
    public event EventHandler? HiddenToTray;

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
            Hide();
            HiddenToTray?.Invoke(this, EventArgs.Empty);
            return;
        }

        base.OnClosing(e);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e) => await _view_model.InitializeAsync();

    private async void OnSpaceSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is SpaceNodeViewModel node)
        {
            await _view_model.SelectSpaceAsync(node);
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

    private void OnPlanSpaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PlanSpaceViewModel plan_space } element)
        {
            return;
        }

        if (e.ClickCount >= 2)
        {
            EndPlanDrag(element);
            _ = _view_model.OpenPlanSpaceCommand.ExecuteAsync(plan_space);
            e.Handled = true;
            return;
        }

        _view_model.SelectPlanSpace(plan_space);
        _plan_drag_space = plan_space;
        _plan_drag_origin_pixels = e.GetPosition(PlanCanvas);
        _plan_drag_origin_x = plan_space.PositionX;
        _plan_drag_origin_z = plan_space.PositionZ;
        _plan_drag_has_moved = false;
        element.CaptureMouse();
        e.Handled = true;
    }

    private void OnPlanCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            _view_model.SelectPlanSpace(null);
        }
    }

    private void OnPlanCanvasRightButtonDown(object sender, MouseButtonEventArgs e) =>
        // Guarda el punto del plano donde se abrirá el editor para crear un
        // espacio justo debajo del cursor.
        _plan_context_position = e.GetPosition(PlanCanvas);

    private async void OnPlanAddSpaceClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string tag }
            || !Enum.TryParse<SpaceShapeKind>(tag, out var shape_kind))
        {
            return;
        }

        var scale = _view_model.PlanPixelScale;
        if (scale <= 0)
        {
            return;
        }

        var position_x = Math.Max(
            0m,
            Math.Round((decimal)((_plan_context_position.X - PlanLayoutCalculator.margin) / scale), 1));
        var position_z = Math.Max(
            0m,
            Math.Round((decimal)((_plan_context_position.Y - PlanLayoutCalculator.margin) / scale), 1));

        await _view_model.AddPlanSpaceAtAsync(position_x, position_z, shape_kind);
    }

    private void OnPlanSpaceMouseMove(object sender, MouseEventArgs e)
    {
        if (_plan_drag_space is not { } plan_space
            || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var position = e.GetPosition(PlanCanvas);
        var delta = position - _plan_drag_origin_pixels;
        if (!_plan_drag_has_moved
            && Math.Abs(delta.X) < plan_drag_threshold_pixels
            && Math.Abs(delta.Y) < plan_drag_threshold_pixels)
        {
            return;
        }

        _plan_drag_has_moved = true;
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
            // Imán a los bordes de los vecinos: los espacios quedan unidos.
            (centimeters_x, centimeters_z) =
                _view_model.SnapPlanPosition(plan_space, centimeters_x, centimeters_z);
        }

        plan_space.MoveToCentimeters(centimeters_x, centimeters_z);
        _view_model.EnsurePlanCanvasFits();

        if (sender is FrameworkElement element)
        {
            element.Cursor = Cursors.SizeAll;
        }

        e.Handled = true;
    }

    private async void OnPlanSpaceMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left
            || _plan_drag_space is not { } plan_space)
        {
            return;
        }

        var has_moved = _plan_drag_has_moved;
        EndPlanDrag(sender as FrameworkElement);

        if (has_moved)
        {
            await _view_model.MovePlanSpaceAsync(
                plan_space,
                plan_space.PositionX,
                plan_space.PositionZ);
        }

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
        _plan_drag_space.RevertPosition();
        EndPlanDrag(sender as FrameworkElement);
    }

    private void EndPlanDrag(FrameworkElement? element)
    {
        _plan_drag_space = null;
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

        // Se inicia el arrastre sin seleccionar el resultado para que el panel
        // de búsqueda no se cierre antes de soltar sobre el plano.
        e.Handled = true;
        StartItemDrag(element, search_result.ItemId, search_result.Name);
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
        var pointer = e.GetPosition(PlanScrollViewer);
        var previous_zoom = _view_model.PlanZoom;
        _view_model.PlanZoom = previous_zoom * (e.Delta > 0 ? 1.15 : 1.0 / 1.15);
        var (horizontal_offset, vertical_offset) = PlanLayoutCalculator.CalculateZoomedOffsets(
            PlanScrollViewer.HorizontalOffset,
            PlanScrollViewer.VerticalOffset,
            pointer.X,
            pointer.Y,
            previous_zoom,
            _view_model.PlanZoom);

        PlanCanvas.UpdateLayout();
        PlanScrollViewer.ScrollToHorizontalOffset(horizontal_offset);
        PlanScrollViewer.ScrollToVerticalOffset(vertical_offset);
        e.Handled = true;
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
        if (!_is_plan_panning)
        {
            return;
        }

        var position = e.GetPosition(PlanScrollViewer);
        var delta = position - _plan_pan_origin;
        _plan_pan_origin = position;
        PlanScrollViewer.ScrollToHorizontalOffset(PlanScrollViewer.HorizontalOffset - delta.X);
        PlanScrollViewer.ScrollToVerticalOffset(PlanScrollViewer.VerticalOffset - delta.Y);
        e.Handled = true;
    }

    private void OnPlanPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_is_plan_panning)
        {
            return;
        }

        EndPlanPan();
        e.Handled = true;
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

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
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

        if (e.Key == Key.F5)
        {
            if (_view_model.RefreshCommand.CanExecute(null))
            {
                _view_model.RefreshCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        // Alt+Izquierda y Retroceso suben un nivel, salvo mientras se escribe
        // en un cuadro de texto (por ejemplo, el buscador).
        if (IsTextInputFocused() is false
            && (e.Key == Key.Back || (e.Key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt)))
        {
            if (_view_model.GoUpCommand.CanExecute(null))
            {
                _view_model.GoUpCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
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
