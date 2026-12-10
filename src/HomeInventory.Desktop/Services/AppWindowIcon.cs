using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Window = System.Windows.Window;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Vuelve a enviar el icono de la app a una ventana ya visible.
/// En el primer arranque el botón de la barra de tareas se crea mientras
/// la ventana de inicio de sesión se está cerrando, y Windows dejaba el
/// icono genérico hasta que la ventana se ocultaba y se mostraba de nuevo.
/// Un WM_SETICON con la ventana ya visible obliga a la barra a redibujarlo.
/// </summary>
public static class AppWindowIcon
{
    private const int wm_seticon = 0x0080;
    private const int icon_small = 0;
    private const int icon_big = 1;
    private const int sm_cxicon = 11;
    private const int sm_cxsmicon = 49;

    // Los HICON deben seguir vivos mientras alguna ventana los use.
    private static readonly Dictionary<int, Icon> _icons_by_size = [];

    /// <summary>Aplica el icono grande y el pequeño a la ventana, si ya tiene identificador.</summary>
    public static bool Apply(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        var dpi = GetDpiForWindow(handle);
        var big_icon = GetIcon(GetSystemMetricsForDpi(sm_cxicon, dpi));
        var small_icon = GetIcon(GetSystemMetricsForDpi(sm_cxsmicon, dpi));
        SendMessage(handle, wm_seticon, icon_big, big_icon.Handle);
        SendMessage(handle, wm_seticon, icon_small, small_icon.Handle);
        return true;
    }

    /// <summary>Icono de la app al tamaño pedido, en caché por tamaño.</summary>
    public static Icon GetIcon(int size)
    {
        var icon_size = Math.Max(16, size);
        lock (_icons_by_size)
        {
            if (!_icons_by_size.TryGetValue(icon_size, out var icon))
            {
                icon = TrayIconService.LoadAppIcon(new System.Drawing.Size(icon_size, icon_size));
                _icons_by_size[icon_size] = icon;
            }

            return icon;
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window_handle, int message, IntPtr w_param, IntPtr l_param);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window_handle);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);
}
