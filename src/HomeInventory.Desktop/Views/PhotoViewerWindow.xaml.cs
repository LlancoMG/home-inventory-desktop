using System.Windows;
using System.Windows.Media;

namespace HomeInventory.Desktop.Views;

public partial class PhotoViewerWindow : Window
{
    public PhotoViewerWindow(ImageSource image)
    {
        InitializeComponent();
        PhotoImage.Source = image;
    }
}
