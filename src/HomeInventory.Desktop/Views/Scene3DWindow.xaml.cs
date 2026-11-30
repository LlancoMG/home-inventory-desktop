using System.Windows;
using HomeInventory.Application.Spaces;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Ventana modal que hospeda la escena 3D. La escena en sí vive en
/// <see cref="Scene3DView"/> para poder reutilizarla en el área central de la
/// ventana principal.
/// </summary>
public partial class Scene3DWindow : Window
{
    public Scene3DWindow(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        Guid? highlight_space_id = null,
        IReadOnlyDictionary<Guid, int>? item_counts = null)
    {
        InitializeComponent();
        SceneView.Load(layout, viewed_space_id, highlight_space_id, item_counts);
    }

    /// <summary>Devuelve la cámara al encuadre inicial de todas las cajas.</summary>
    public void ResetView() => SceneView.ResetView();

    /// <summary>Vuela hasta la caja seleccionada, si hay una.</summary>
    public void FlyToSelection() => SceneView.FlyToSelection();
}
