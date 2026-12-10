namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Reglas de los campos numéricos enteros del editor 3D (milímetros y grados).
/// Solo se aceptan dígitos: así no entran letras ni símbolos, y tampoco
/// separadores de miles o decimales que la cultura del enlace podría leer de
/// otra forma (por ejemplo, «1.500» leído como 1,5).
/// </summary>
public static class NumericInputFilter
{
    /// <summary>Cantidad máxima de dígitos; alcanza para 999 m en milímetros.</summary>
    public const int maximum_digits = 6;

    /// <summary>Indica si el texto que se quiere escribir o pegar es válido.</summary>
    public static bool IsAllowedInput(string? text) =>
        !string.IsNullOrEmpty(text) && text.All(char.IsAsciiDigit);

    /// <summary>
    /// Indica si el texto completo del campo, después de la edición, sigue
    /// siendo un número entero aceptable. Se permite vacío mientras se escribe.
    /// </summary>
    public static bool IsAllowedText(string? text) =>
        text is null
        || text.Length == 0
        || (text.Length <= maximum_digits && text.All(char.IsAsciiDigit));

    /// <summary>
    /// Convierte el texto final del campo a número. Devuelve <c>false</c> si
    /// está vacío o no es un entero, para restaurar el valor anterior.
    /// </summary>
    public static bool TryParse(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text) || !IsAllowedText(text.Trim()))
        {
            return false;
        }

        value = int.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }
}
