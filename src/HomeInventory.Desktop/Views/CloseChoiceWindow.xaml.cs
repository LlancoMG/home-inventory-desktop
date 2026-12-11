using System.Windows;

namespace HomeInventory.Desktop.Views;

/// <summary>Qué hacer al cerrar la ventana principal.</summary>
public enum CloseChoice
{
    Cancel,
    KeepInBackground,
    Logout,
    Exit
}

/// <summary>
/// Pregunta al cerrar la ventana principal si se sale de la app, si queda en la
/// bandeja con el asistente y los avisos activos, o si se cierra la sesión.
/// </summary>
public partial class CloseChoiceWindow : Window
{
    public CloseChoiceWindow()
    {
        InitializeComponent();
    }

    public CloseChoice Choice { get; private set; } = CloseChoice.Cancel;

    private void OnBackgroundClick(object sender, RoutedEventArgs e) => Choose(CloseChoice.KeepInBackground);

    private void OnLogoutClick(object sender, RoutedEventArgs e) => Choose(CloseChoice.Logout);

    private void OnExitClick(object sender, RoutedEventArgs e) => Choose(CloseChoice.Exit);

    private void Choose(CloseChoice choice)
    {
        Choice = choice;
        DialogResult = true;
    }
}
