using System.Windows;
using HomeInventory.Application.Common;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;

namespace HomeInventory.Desktop.Views;

public partial class NotificationsWindow : Window
{
    private readonly NotificationsViewModel _view_model;

    public NotificationsWindow(IInventoryService inventory_service, IClock? clock = null)
    {
        InitializeComponent();
        _view_model = new NotificationsViewModel(inventory_service, clock);
        DataContext = _view_model;
    }

    /// <summary>
    /// Indica si se leyó, pospuso o descartó algún aviso mientras la ventana
    /// estuvo abierta, para refrescar el contador de la pantalla principal.
    /// </summary>
    public bool HasChanges => _view_model.HasChanges;

    private async void OnLoaded(object sender, RoutedEventArgs e) =>
        await _view_model.InitializeAsync();
}
