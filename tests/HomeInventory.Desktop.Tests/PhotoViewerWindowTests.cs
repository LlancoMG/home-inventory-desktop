using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using HomeInventory.Desktop.Views;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PhotoViewerWindowTests
{
    [Fact]
    public void PhotoViewerWindow_LoadsXamlAndShowsImage()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                // WPF admite una sola Application por proceso y, una vez cerrada,
                // Window.Show() deja de crear ventanas en las demás pruebas: se
                // reutiliza si ya existe y no se cierra al terminar.
                var application = System.Windows.Application.Current ?? new System.Windows.Application();
                application.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/HomeInventory.Desktop;component/Themes/Dark.xaml")
                });
                application.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/HomeInventory.Desktop;component/Themes/BaseStyles.xaml")
                });

                var image = new BitmapImage();
                var window = new PhotoViewerWindow(image);
                var photo = window.FindName("PhotoImage") as Image;

                Assert.NotNull(photo);
                Assert.Same(image, photo!.Source);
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
}
