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
                var application = new System.Windows.Application();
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

                application.Shutdown();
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
