using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using HomeInventory.Desktop.Services;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Icono de la barra de tareas desde el primer arranque: la ventana visible
/// recibe el icono de la app en tamaño grande y pequeño.
/// </summary>
public sealed class AppWindowIconTests
{
    private const int wm_geticon = 0x007F;

    [Fact]
    public void GetIcon_ReturnsTheAppIcon_AtTheRequestedSize_AndReusesIt()
    {
        var big_icon = AppWindowIcon.GetIcon(32);

        Assert.Equal(32, big_icon.Width);
        Assert.Same(big_icon, AppWindowIcon.GetIcon(32));
        Assert.Equal(16, AppWindowIcon.GetIcon(4).Width);
    }

    [Fact]
    public void Apply_SetsTheBigAndSmallIcons_OnAVisibleWindow()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new Window { Width = 200, Height = 120, ShowActivated = false, Left = -3000, Top = -3000 };
                Assert.False(AppWindowIcon.Apply(window));

                window.Show();
                var handle = new WindowInteropHelper(window).Handle;

                Assert.True(AppWindowIcon.Apply(window));
                var big_handle = SendMessage(handle, wm_geticon, 1, IntPtr.Zero);
                var small_handle = SendMessage(handle, wm_geticon, 0, IntPtr.Zero);
                window.Close();

                Assert.NotEqual(IntPtr.Zero, big_handle);
                Assert.NotEqual(IntPtr.Zero, small_handle);
                Assert.NotEqual(big_handle, small_handle);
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

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window_handle, int message, IntPtr w_param, IntPtr l_param);
}
