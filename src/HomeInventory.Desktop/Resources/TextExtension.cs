using System.Globalization;
using System.Resources;
using System.Windows.Markup;

namespace HomeInventory.Desktop.Resources;

/// <summary>
/// Textos de la interfaz guardados en <c>Resources/Strings.resx</c> (T-12.03).
/// Hoy solo existe el español (recurso neutro); otro idioma se agrega con un
/// <c>Strings.xx.resx</c> sin tocar las vistas.
/// </summary>
public static class UiText
{
    private static readonly ResourceManager _resource_manager = new(
        "HomeInventory.Desktop.Resources.Strings",
        typeof(UiText).Assembly);

    /// <summary>Texto de la clave, o la clave entre corchetes si no existe (así se nota en pantalla).</summary>
    public static string Get(string key, CultureInfo? culture = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return _resource_manager.GetString(key, culture ?? CultureInfo.CurrentUICulture) ?? $"[{key}]";
    }

    public static bool Contains(string key) =>
        _resource_manager.GetString(key, CultureInfo.InvariantCulture) is not null;
}

/// <summary>Uso en XAML: <c>Text="{res:Text MainWindow_Guardar}"</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TextExtension : MarkupExtension
{
    public TextExtension()
    {
    }

    public TextExtension(string key)
    {
        Key = key;
    }

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) => UiText.Get(Key);
}
