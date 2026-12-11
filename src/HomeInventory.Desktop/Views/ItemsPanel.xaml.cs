using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HomeInventory.Application.Common;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;

namespace HomeInventory.Desktop.Views;

/// <summary>Panel desplegable con todos los artículos del hogar y sus filtros.</summary>
public partial class ItemsPanel : UserControl, IPanelContent
{
    private readonly ItemsBrowserViewModel _view_model;
    private bool _is_loaded;

    public ItemsPanel(IInventoryService inventory_service, IClock? clock = null)
    {
        InitializeComponent();
        _view_model = new ItemsBrowserViewModel(inventory_service, clock);
        _view_model.ItemPicked += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        ItemList.KeyDown += OnItemListKeyDown;
        DataContext = _view_model;
    }

    public event EventHandler? CloseRequested;

    public ItemsBrowserViewModel ViewModel => _view_model;

    /// <summary>Artículo elegido para ubicarlo en el plano, o <c>null</c> si se cerró sin elegir.</summary>
    public ItemBrowserRowViewModel? PickedItem => _view_model.PickedItem;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_is_loaded)
        {
            return;
        }

        _is_loaded = true;
        FilterBox.Focus();
        await _view_model.InitializeAsync();
    }

    private void OnItemListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ItemList.SelectedItem is ItemBrowserRowViewModel row)
        {
            e.Handled = true;
            _view_model.OpenItemCommand.Execute(row);
        }
    }
}
