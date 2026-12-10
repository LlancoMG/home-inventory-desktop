using System.Globalization;
using System.Text;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Valida y normaliza localmente la salida del modelo de visión antes de
/// ofrecerla al usuario. El modelo es una fuente no confiable: nunca puede crear
/// categorías, unidades ni atributos fuera del esquema permitido.
/// </summary>
public static class AssistantCandidateValidator
{
    public const decimal minimum_quantity = 0.1m;
    public const decimal maximum_quantity = 9999m;
    public const decimal confidence_threshold = 0.7m;
    public const int maximum_name_length = 200;
    public const int maximum_brand_length = 100;
    public const int minimum_barcode_length = 6;
    public const int maximum_barcode_length = 14;
    public const int maximum_attribute_value_length = 200;

    private const string fallback_category_name = "Otros";

    public static Result<IReadOnlyList<AssistantDraftItem>> Validate(
        AssistantPhotoAnalysis analysis,
        IReadOnlyList<AssistantCategoryOption> categories)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(categories);

        if (categories.Count == 0)
        {
            return Result<IReadOnlyList<AssistantDraftItem>>.Failure(
                AssistantErrors.NoCategoriesAvailable);
        }

        var fallback_category = FindFallbackCategory(categories);
        var drafts = new List<AssistantDraftItem>();

        foreach (var detected in analysis.Items.Take(AssistantConversation.maximum_items))
        {
            var name = NormalizeText(detected.Name, maximum_name_length);
            if (name is null)
            {
                continue;
            }

            var is_estimated = detected.Confidence < confidence_threshold;
            var (quantity, quantity_estimated) = NormalizeQuantity(detected.Quantity);
            var (unit, unit_estimated) = NormalizeUnit(detected.Unit);
            var (category, category_estimated) = ResolveCategory(
                detected.CategoryName,
                categories,
                fallback_category);

            is_estimated = is_estimated || quantity_estimated || unit_estimated || category_estimated;

            var brand = NormalizeText(detected.Brand, maximum_brand_length);
            var barcode = NormalizeBarcode(detected.Barcode);
            var expiry_date = NormalizeExpiryDate(detected.ExpiryDate);
            var attributes = FilterAttributes(detected.Attributes, category);

            drafts.Add(new AssistantDraftItem(
                name,
                category.Name,
                quantity,
                unit,
                expiry_date,
                brand,
                barcode,
                is_estimated,
                attributes)
            {
                CategoryId = category.CategoryId,
                PhotoBox = detected.Box
            });
        }

        return Result<IReadOnlyList<AssistantDraftItem>>.Success(drafts);
    }

    private static (decimal Quantity, bool IsEstimated) NormalizeQuantity(decimal? raw_quantity)
    {
        if (raw_quantity is null)
        {
            return (1m, true);
        }

        if (raw_quantity.Value < minimum_quantity)
        {
            return (raw_quantity.Value <= 0m ? 1m : minimum_quantity, true);
        }

        if (raw_quantity.Value > maximum_quantity)
        {
            return (maximum_quantity, true);
        }

        return (decimal.Round(raw_quantity.Value, 2, MidpointRounding.AwayFromZero), false);
    }

    private static (UnitOfMeasure Unit, bool IsEstimated) NormalizeUnit(string? raw_unit)
    {
        if (string.IsNullOrWhiteSpace(raw_unit))
        {
            return (UnitOfMeasure.Unit, true);
        }

        var normalized = NormalizeKey(raw_unit);
        return normalized switch
        {
            "unit" or "unidad" or "unidades" or "u" or "ud" or "uds" or "pz" or
            "pieza" or "piezas" or "botella" or "botellas" or "lata" or "latas" or
            "frasco" or "frascos"
                => (UnitOfMeasure.Unit, false),
            "kilogram" or "kilogramo" or "kilogramos" or "kilo" or "kilos" or "kg" or "kgs"
                => (UnitOfMeasure.Kilogram, false),
            "gram" or "gramo" or "gramos" or "g" or "gr" or "grs"
                => (UnitOfMeasure.Gram, false),
            "liter" or "litro" or "litros" or "l" or "lt" or "lts"
                => (UnitOfMeasure.Liter, false),
            "milliliter" or "mililitro" or "mililitros" or "ml" or "cc"
                => (UnitOfMeasure.Milliliter, false),
            "package" or "paquete" or "paquetes" or "pack" or "packs" or
            "caja" or "cajas" or "bolsa" or "bolsas" or "paq" or "pq"
                => (UnitOfMeasure.Package, false),
            _ => (UnitOfMeasure.Unit, true)
        };
    }

    private static AssistantCategoryOption FindFallbackCategory(
        IReadOnlyList<AssistantCategoryOption> categories)
    {
        return categories.FirstOrDefault(category =>
                   string.Equals(
                       NormalizeKey(category.Name),
                       NormalizeKey(fallback_category_name),
                       StringComparison.Ordinal))
               ?? categories[0];
    }

    private static (AssistantCategoryOption Category, bool IsEstimated) ResolveCategory(
        string? suggested_category,
        IReadOnlyList<AssistantCategoryOption> categories,
        AssistantCategoryOption fallback_category)
    {
        if (string.IsNullOrWhiteSpace(suggested_category))
        {
            return (fallback_category, true);
        }

        var key = NormalizeKey(suggested_category);
        var exact = categories.FirstOrDefault(category =>
            string.Equals(NormalizeKey(category.Name), key, StringComparison.Ordinal));
        if (exact is not null)
        {
            return (exact, false);
        }

        return (fallback_category, true);
    }

    private static DateOnly? NormalizeExpiryDate(DateOnly? expiry_date)
    {
        if (expiry_date is not { } date)
        {
            return null;
        }

        return date.Year is >= 1990 and <= 2100 ? date : null;
    }

    private static string? NormalizeBarcode(string? raw_barcode)
    {
        if (string.IsNullOrWhiteSpace(raw_barcode))
        {
            return null;
        }

        var digits = new string(raw_barcode
            .Trim()
            .Where(character => character is not (' ' or '-'))
            .ToArray());
        return digits.Length is >= minimum_barcode_length and <= maximum_barcode_length
               && digits.All(char.IsAsciiDigit)
            ? digits
            : null;
    }

    private static IReadOnlyDictionary<string, string>? FilterAttributes(
        IReadOnlyDictionary<string, string>? raw_attributes,
        AssistantCategoryOption category)
    {
        if (raw_attributes is null || raw_attributes.Count == 0 || category.Fields.Count == 0)
        {
            return null;
        }

        var fields_by_key = new Dictionary<string, AssistantCategoryField>(StringComparer.Ordinal);
        foreach (var field in category.Fields)
        {
            fields_by_key.TryAdd(NormalizeKey(field.Key), field);
            fields_by_key.TryAdd(NormalizeKey(field.Label), field);
        }

        var validated = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (raw_key, raw_value) in raw_attributes)
        {
            var lookup_key = NormalizeKey(raw_key);
            if (!fields_by_key.TryGetValue(lookup_key, out var field))
            {
                continue;
            }

            var normalized_value = ValidateAttributeValue(field, raw_value);
            if (normalized_value is not null)
            {
                validated[field.Key] = normalized_value;
            }
        }

        return validated.Count == 0 ? null : validated;
    }

    private static string? ValidateAttributeValue(AssistantCategoryField field, string? raw_value)
    {
        var trimmed = NormalizeText(raw_value, maximum_attribute_value_length);
        if (trimmed is null)
        {
            return null;
        }

        return field.DataType switch
        {
            CategoryFieldDataType.Text => trimmed,
            CategoryFieldDataType.Number => ValidateNumber(trimmed),
            CategoryFieldDataType.Date => ValidateDate(trimmed),
            CategoryFieldDataType.Boolean => ValidateBoolean(trimmed),
            CategoryFieldDataType.Choice => ValidateChoice(trimmed, field.Options),
            _ => null
        };
    }

    private static string? ValidateNumber(string value)
    {
        var normalized = value.Replace(',', '.');
        return decimal.TryParse(
            normalized,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out var number)
            ? number.ToString("0.####", CultureInfo.InvariantCulture)
            : null;
    }

    private static string? ValidateDate(string value)
    {
        if (DateOnly.TryParseExact(
            value,
            ["yyyy-MM-dd", "dd/MM/yyyy", "dd-MM-yyyy"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date))
        {
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return null;
    }

    private static string? ValidateBoolean(string value) =>
        NormalizeKey(value) switch
        {
            "true" or "si" or "1" => "true",
            "false" or "no" or "0" => "false",
            _ => null
        };

    private static string? ValidateChoice(string value, IReadOnlyList<string> options) =>
        options.FirstOrDefault(option =>
            string.Equals(option.Trim(), value, StringComparison.OrdinalIgnoreCase));

    private static string? NormalizeText(string? value, int maximum_length)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maximum_length
            ? trimmed
            : trimmed[..maximum_length].TrimEnd();
    }

    private static string NormalizeKey(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
