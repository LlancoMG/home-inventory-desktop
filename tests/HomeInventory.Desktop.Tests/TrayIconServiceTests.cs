using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using HomeInventory.Desktop.Services;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class TrayIconServiceTests
{
    [Fact]
    public void TrayIcon_MenuInvokesCallbacksAndDisposeHidesIcon()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var open_count = 0;
                var exit_count = 0;
                var tray = new TrayIconService(() => open_count++, () => exit_count++);
                var notify_icon = GetNotifyIcon(tray);

                Assert.True(notify_icon.Visible);
                Assert.Equal("Inventario del Hogar", notify_icon.Text);

                var menu = notify_icon.ContextMenuStrip;
                Assert.NotNull(menu);
                Assert.Equal(3, menu!.Items.Count);

                ((ToolStripMenuItem)menu.Items[0]).PerformClick();
                Assert.Equal(1, open_count);

                ((ToolStripMenuItem)menu.Items[2]).PerformClick();
                Assert.Equal(1, exit_count);

                tray.ShowBalloon("Inventario del Hogar", "Servidor activo.");
                tray.Dispose();
                Assert.False(notify_icon.Visible);

                // El segundo Dispose debe ser idempotente.
                tray.Dispose();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    private static NotifyIcon GetNotifyIcon(TrayIconService tray)
    {
        var field = typeof(TrayIconService).GetField(
            "_notify_icon",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        return (NotifyIcon)field!.GetValue(tray)!;
    }
}
