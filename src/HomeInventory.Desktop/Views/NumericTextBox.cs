using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HomeInventory.Desktop.Presentation;

namespace HomeInventory.Desktop.Views;

/// <summary>
/// Comportamiento adjunto para cajas de texto que solo aceptan enteros: filtra
/// lo que se escribe y lo que se pega con <see cref="NumericInputFilter"/>.
/// Se usa en <c>local:NumericTextBox.IsIntegerOnly="True"</c>.
/// </summary>
public static class NumericTextBox
{
    public static readonly DependencyProperty IsIntegerOnlyProperty =
        DependencyProperty.RegisterAttached(
            "IsIntegerOnly",
            typeof(bool),
            typeof(NumericTextBox),
            new PropertyMetadata(false, OnIsIntegerOnlyChanged));

    public static bool GetIsIntegerOnly(DependencyObject element) =>
        (bool)element.GetValue(IsIntegerOnlyProperty);

    public static void SetIsIntegerOnly(DependencyObject element, bool value) =>
        element.SetValue(IsIntegerOnlyProperty, value);

    private static void OnIsIntegerOnlyChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBox text_box)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            text_box.PreviewTextInput += OnPreviewTextInput;
            text_box.PreviewKeyDown += OnPreviewKeyDown;
            DataObject.AddPastingHandler(text_box, OnPasting);
            InputMethod.SetIsInputMethodEnabled(text_box, false);
        }
        else
        {
            text_box.PreviewTextInput -= OnPreviewTextInput;
            text_box.PreviewKeyDown -= OnPreviewKeyDown;
            DataObject.RemovePastingHandler(text_box, OnPasting);
        }
    }

    private static void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is not TextBox text_box)
        {
            return;
        }

        e.Handled = !NumericInputFilter.IsAllowedInput(e.Text)
            || !NumericInputFilter.IsAllowedText(PreviewText(text_box, e.Text));
    }

    /// <summary>El espacio no pasa por <c>PreviewTextInput</c>; se bloquea aquí.</summary>
    private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space)
        {
            e.Handled = true;
        }
    }

    private static void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (sender is not TextBox text_box
            || e.DataObject.GetData(DataFormats.UnicodeText) is not string pasted)
        {
            e.CancelCommand();
            return;
        }

        var trimmed = pasted.Trim();
        if (!NumericInputFilter.IsAllowedInput(trimmed)
            || !NumericInputFilter.IsAllowedText(PreviewText(text_box, trimmed)))
        {
            e.CancelCommand();
        }
    }

    private static string PreviewText(TextBox text_box, string inserted)
    {
        var text = text_box.Text ?? string.Empty;
        var start = Math.Clamp(text_box.SelectionStart, 0, text.Length);
        var length = Math.Clamp(text_box.SelectionLength, 0, text.Length - start);
        return text.Remove(start, length).Insert(start, inserted);
    }
}
