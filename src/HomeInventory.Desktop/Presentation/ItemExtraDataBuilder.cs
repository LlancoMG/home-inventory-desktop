using System.Globalization;
using HomeInventory.Application.Categories;
using HomeInventory.Domain.Catalog;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Convierte y valida los valores del formulario de artículo según los campos
/// definidos por la categoría. Los valores se guardan normalizados en ExtraData.
/// </summary>
public static class ItemExtraDataBuilder
{
    /// <summary>
    /// Al cambiar la categoría de un artículo pasa los valores de los campos que
    /// las dos categorías tienen en común (misma clave o, si no, mismo nombre
    /// visible) a las claves de la nueva. Los campos que la nueva categoría no
    /// tiene quedan afuera y se pierden al guardar.
    /// </summary>
    public static IReadOnlyDictionary<string, string> CarryOver(
        IReadOnlyList<CategoryFieldDto> previous_fields,
        IReadOnlyDictionary<string, string> previous_values,
        IReadOnlyList<CategoryFieldDto> next_fields)
    {
        var values_by_key = new Dictionary<string, string>(previous_values, StringComparer.OrdinalIgnoreCase);
        var values_by_label = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in previous_fields)
        {
            if (values_by_key.TryGetValue(field.Key, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                values_by_label.TryAdd(field.Label.Trim(), value);
            }
        }

        var carried = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in next_fields)
        {
            if (values_by_key.TryGetValue(field.Key, out var by_key) && !string.IsNullOrWhiteSpace(by_key))
            {
                carried[field.Key] = by_key;
            }
            else if (values_by_label.TryGetValue(field.Label.Trim(), out var by_label))
            {
                carried[field.Key] = by_label;
            }
        }

        return carried;
    }

    public static bool TryBuild(
        IReadOnlyList<CategoryFieldDto> fields,
        IReadOnlyDictionary<string, string?> raw_values,
        out IReadOnlyDictionary<string, string> extra_data,
        out string? error_message)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var field in fields.OrderBy(field => field.SortOrder).ThenBy(field => field.Label))
        {
            raw_values.TryGetValue(field.Key, out var raw_value);
            var text = raw_value?.Trim();

            if (string.IsNullOrEmpty(text))
            {
                if (field.IsRequired)
                {
                    extra_data = values;
                    error_message = $"El campo «{field.Label}» es obligatorio.";
                    return false;
                }

                continue;
            }

            if (!TryNormalize(field, text, out var normalized_value, out var field_error))
            {
                extra_data = values;
                error_message = $"El campo «{field.Label}» {field_error}";
                return false;
            }

            values[field.Key] = normalized_value;
        }

        extra_data = values;
        error_message = null;
        return true;
    }

    private static bool TryNormalize(
        CategoryFieldDto field,
        string value,
        out string normalized_value,
        out string error_message)
    {
        normalized_value = value;
        error_message = string.Empty;

        switch (field.DataType)
        {
            case CategoryFieldDataType.Text:
                return true;

            case CategoryFieldDataType.Number:
                if (TryParseNumber(value, out var number))
                {
                    normalized_value = number.ToString(CultureInfo.InvariantCulture);
                    return true;
                }

                error_message = "debe ser un número válido.";
                return false;

            case CategoryFieldDataType.Date:
                if (TryParseDate(value, out var date))
                {
                    normalized_value = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    return true;
                }

                error_message = "debe ser una fecha válida.";
                return false;

            case CategoryFieldDataType.Boolean:
                if (TryParseBoolean(value, out var boolean_value))
                {
                    normalized_value = boolean_value ? "true" : "false";
                    return true;
                }

                error_message = "debe ser sí o no.";
                return false;

            case CategoryFieldDataType.Choice:
                var option = field.Options.FirstOrDefault(candidate =>
                    string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase));
                if (option is not null)
                {
                    normalized_value = option;
                    return true;
                }

                error_message = field.Options.Count == 0
                    ? "no tiene opciones configuradas."
                    : $"debe ser una de estas opciones: {string.Join(", ", field.Options)}.";
                return false;

            default:
                error_message = "tiene un tipo no admitido.";
                return false;
        }
    }

    private static bool TryParseNumber(string value, out decimal number) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out number)
        || decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number);

    private static bool TryParseDate(string value, out DateOnly date) =>
        DateOnly.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out date)
        || DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool TryParseBoolean(string value, out bool boolean_value)
    {
        if (bool.TryParse(value, out boolean_value))
        {
            return true;
        }

        if (value is "1" or "sí" or "si" or "Sí" or "Si")
        {
            boolean_value = true;
            return true;
        }

        if (value is "0" or "no" or "No")
        {
            boolean_value = false;
            return true;
        }

        boolean_value = false;
        return false;
    }
}
