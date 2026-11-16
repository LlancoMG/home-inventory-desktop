using System.Drawing;
using System.Windows.Forms;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Icono de la bandeja del sistema. Permite volver a mostrar la ventana o salir
/// de la aplicación, de modo que el servidor local siga activo con la ventana
/// cerrada.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notify_icon;
    private readonly ContextMenuStrip _menu;
    private bool _disposed;

    public TrayIconService(Action open, Action exit)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(exit);

        var open_item = new ToolStripMenuItem("Abrir");
        open_item.Click += (_, _) => open();

        var exit_item = new ToolStripMenuItem("Salir");
        exit_item.Click += (_, _) => exit();

        _menu = new ContextMenuStrip();
        _menu.Items.Add(open_item);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exit_item);

        _notify_icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Inventario del Hogar",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notify_icon.DoubleClick += (_, _) => open();
    }

    public void ShowBalloon(string title, string message)
    {
        if (_disposed)
        {
            return;
        }

        _notify_icon.ShowBalloonTip(3000, title, message, ToolTipIcon.Info);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notify_icon.Visible = false;
        _notify_icon.Dispose();
        _menu.Dispose();
    }
}
