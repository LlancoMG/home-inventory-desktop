using System.Windows;
using System.Windows.Controls;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Diálogo breve que pide un texto, por ejemplo el nombre de un espacio
/// duplicado. Aceptar queda deshabilitado mientras el texto esté vacío.
/// </summary>
public partial class TextPromptWindow : Window
{
    public TextPromptWindow(string title, string message, string initial_value)
    {
        InitializeComponent();
        Title = title;
        HeaderText.Text = title;
        MessageText.Text = message;
        ValueBox.Text = initial_value;
        ValueBox.SelectAll();
        UpdateAcceptButton();
    }

    public string Value => ValueBox.Text.Trim();

    private void OnValueChanged(object sender, TextChangedEventArgs e) => UpdateAcceptButton();

    private void UpdateAcceptButton() =>
        AcceptButton.IsEnabled = !string.IsNullOrWhiteSpace(ValueBox.Text);

    private void OnAcceptClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ValueBox.Text))
        {
            return;
        }

        DialogResult = true;
    }
}
