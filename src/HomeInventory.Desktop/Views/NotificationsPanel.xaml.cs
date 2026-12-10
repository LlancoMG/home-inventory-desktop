using System.Windows;
using System.Windows.Controls;
using HomeInventory.Application.Common;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;

namespace HomeInventory.Desktop.Views;

/// <summary>Panel desplegable de notificaciones.</summary>
public partial class NotificationsPanel : UserControl
{
    private readonly NotificationsViewModel _view_model;
    private bool _is_loaded;

    public NotificationsPanel(IInventoryService inventory_service, IClock? clock = null)
    {
        InitializeComponent();
        _view_model = new NotificationsViewModel(inventory_service, clock);
        DataContext = _view_model;
    }

    /// <summary>Se leyó, pospuso o descartó algún aviso: hay que refrescar el contador.</summary>
    public bool HasChanges => _view_model.HasChanges;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_is_loaded)
        {
            return;
        }

        _is_loaded = true;
        await _view_model.InitializeAsync();
    }
}
