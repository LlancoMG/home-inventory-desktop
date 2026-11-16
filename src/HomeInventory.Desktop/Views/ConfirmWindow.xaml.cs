using System.Windows;

namespace HomeInventory.Desktop.Views;

public partial class ConfirmWindow : Window
{
    public ConfirmWindow(string title, string message)
    {
        InitializeComponent();
        Title = title;
        Message = message;
        DataContext = this;
    }

    public string Message { get; }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
