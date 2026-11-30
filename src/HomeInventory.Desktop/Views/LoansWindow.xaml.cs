using System.Windows;
using HomeInventory.Application.Common;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;

namespace HomeInventory.Desktop.Views;

public partial class LoansWindow : Window
{
    private readonly LoansViewModel _view_model;

    public LoansWindow(IInventoryService inventory_service, IClock? clock = null)
    {
        InitializeComponent();
        _view_model = new LoansViewModel(inventory_service, clock);
        DataContext = _view_model;
    }

    /// <summary>
    /// Indica si se prestó o devolvió algo mientras la ventana estuvo abierta,
    /// para que la pantalla principal refresque sus datos al cerrarla.
    /// </summary>
    public bool HasChanges => _view_model.HasChanges;

    private async void OnLoaded(object sender, RoutedEventArgs e) =>
        await _view_model.InitializeAsync();
}
