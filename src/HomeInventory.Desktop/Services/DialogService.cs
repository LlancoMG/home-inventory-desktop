using System.Windows;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Views;
using Microsoft.Win32;

namespace HomeInventory.Desktop.Services;

public sealed class DialogService : IDialogService
{
    private readonly SessionService _session;
    private readonly IInventoryService _inventory_service;
    private readonly IThemeService _theme_service;

    public DialogService(
        SessionService session,
        IInventoryService inventory_service,
        IThemeService theme_service)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _inventory_service = inventory_service ?? throw new ArgumentNullException(nameof(inventory_service));
        _theme_service = theme_service ?? throw new ArgumentNullException(nameof(theme_service));
    }

    public bool Confirm(string title, string message)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        var window = new ConfirmWindow(title, message);
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true;
    }

    public void ShowError(string message)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is null)
        {
            MessageBox.Show(message, "Inventario del Hogar", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            MessageBox.Show(owner, message, "Inventario del Hogar", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public void ShowInfo(string message)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is null)
        {
            MessageBox.Show(message, "Inventario del Hogar", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(owner, message, "Inventario del Hogar", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    public string? PickImageFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Seleccionar foto del artículo",
            Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.webp|Todos los archivos|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog(System.Windows.Application.Current?.MainWindow) == true ? dialog.FileName : null;
    }

    public ItemEditorResult? ShowItemEditor(ItemEditorContext context)
    {
        var window = new ItemEditorWindow(context);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true ? window.Result : null;
    }

    public SpaceEditorResult? ShowSpaceEditor(SpaceEditorContext context)
    {
        var window = new SpaceEditorWindow(context);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true ? window.Result : null;
    }

    public bool ShowChangePassword()
    {
        var window = new ChangePasswordWindow(_session);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true;
    }

    public bool ShowPreferences()
    {
        var window = new PreferencesWindow(_inventory_service, _theme_service);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true;
    }

    public bool ShowLoans()
    {
        var window = new LoansWindow(_inventory_service);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
        return window.HasChanges;
    }

    public bool ShowNotifications()
    {
        var window = new NotificationsWindow(_inventory_service);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
        return window.HasChanges;
    }

    public void ShowScene3D(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        Guid? highlight_space_id = null)
    {
        var window = new Scene3DWindow(layout, viewed_space_id, highlight_space_id);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
    }
}
