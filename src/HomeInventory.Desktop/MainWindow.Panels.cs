using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HomeInventory.Desktop.Services;

namespace HomeInventory.Desktop;

/// <summary>
/// Paneles desplegables de la barra superior: se muestran sobre el contenido,
/// debajo de la barra y alineados a la derecha, sin abrir otra ventana.
/// </summary>
public partial class MainWindow : IPanelHost
{
    private TaskCompletionSource? _panel_completion;
    private IPanelContent? _panel_content;

    public string? OpenPanelKey { get; private set; }

    public Task ShowPanelAsync(PanelRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ClosePanel();

        OpenPanelKey = request.Key;
        PanelTitleText.Text = request.Title;
        PanelTitleIcon.Data = request.Icon;
        PanelTitleIcon.Visibility = request.Icon is null ? Visibility.Collapsed : Visibility.Visible;
        PanelDrawer.Width = request.Width;
        PanelDrawer.VerticalAlignment = request.FullHeight ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        PanelContent.Content = request.Content;
        _panel_content = request.Content as IPanelContent;
        if (_panel_content is not null)
        {
            _panel_content.CloseRequested += OnPanelContentCloseRequested;
        }

        PanelOverlay.Visibility = Visibility.Visible;
        AnimatePanelIn();

        _panel_completion = new TaskCompletionSource();
        return _panel_completion.Task;
    }

    public void ClosePanel()
    {
        if (_panel_completion is not { } completion)
        {
            return;
        }

        _panel_completion = null;
        if (_panel_content is not null)
        {
            _panel_content.CloseRequested -= OnPanelContentCloseRequested;
            _panel_content = null;
        }

        PanelContent.Content = null;
        PanelOverlay.Visibility = Visibility.Collapsed;
        OpenPanelKey = null;
        completion.TrySetResult();
    }

    /// <summary>
    /// Esc cierra el panel, salvo que lo use un control desplegado dentro de
    /// él (una lista o un calendario abiertos se cierran primero).
    /// </summary>
    private bool TryClosePanelWithEscape(KeyEventArgs e)
    {
        if (e.Key != Key.Escape
            || PanelOverlay.Visibility != Visibility.Visible
            || IsInsideOpenDropDown(e.OriginalSource as DependencyObject))
        {
            return false;
        }

        ClosePanel();
        return true;
    }

    private void OnPanelContentCloseRequested(object? sender, EventArgs e) => ClosePanel();

    private void OnPanelCloseClick(object sender, RoutedEventArgs e) => ClosePanel();

    // Clic fuera del panel (sobre el contenido de la ventana): se cierra.
    private void OnPanelOverlayMouseDown(object sender, MouseButtonEventArgs e)
    {
        ClosePanel();
        e.Handled = true;
    }

    private void AnimatePanelIn()
    {
        var duration = TimeSpan.FromMilliseconds(140);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        PanelDrawer.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        PanelDrawerOffset.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(-8, 0, duration) { EasingFunction = easing });
    }

    private static bool IsInsideOpenDropDown(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is ComboBox { IsDropDownOpen: true } or DatePicker { IsDropDownOpen: true })
            {
                return true;
            }

            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }

        return false;
    }
}
