using System.Windows;
using System.Windows.Controls;
using HomeInventory.Application.Common;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;

namespace HomeInventory.Desktop.Views;

/// <summary>Panel desplegable «Préstamos».</summary>
public partial class LoansPanel : UserControl
{
    private readonly LoansViewModel _view_model;
    private bool _is_loaded;

    public LoansPanel(
        IInventoryService inventory_service,
        IClock? clock = null,
        Func<string, string, bool>? confirm = null)
    {
        InitializeComponent();
        _view_model = new LoansViewModel(inventory_service, clock, confirm);
        DataContext = _view_model;
    }

    /// <summary>Se prestó, devolvió o creó un contacto: la pantalla principal debe refrescarse.</summary>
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
