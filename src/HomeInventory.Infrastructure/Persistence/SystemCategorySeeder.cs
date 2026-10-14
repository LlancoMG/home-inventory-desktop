using HomeInventory.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Infrastructure.Persistence;

public sealed class SystemCategorySeeder
{
    private static readonly CategoryDefinition[] definitions =
    [
        new("Comida", "food", "#44AA66", [new("brand", "Marca", CategoryFieldDataType.Text), new("barcode", "Código de barras", CategoryFieldDataType.Text)]),
        new("Ropa", "shirt", "#4488CC", [new("size", "Talla", CategoryFieldDataType.Text), new("season", "Temporada", CategoryFieldDataType.Text), new("color", "Color", CategoryFieldDataType.Text), new("material", "Material", CategoryFieldDataType.Text)]),
        new("Objetos importantes", "star", "#CC8844", [new("estimated_value", "Valor estimado", CategoryFieldDataType.Number), new("serial_number", "Número de serie", CategoryFieldDataType.Text), new("warranty_until", "Garantía hasta", CategoryFieldDataType.Date)]),
        new("Herramientas", "tool", "#777777", []),
        new("Documentos", "document", "#AA6688", []),
        new("Electrónica", "device", "#6655AA", [new("serial_number", "Número de serie", CategoryFieldDataType.Text)]),
        new("Otros", "box", "#888888", [])
    ];

    public async Task SeedAsync(AppDbContext db_context, CancellationToken cancellation_token)
    {
        var existing_categories = await db_context.Categories
            .IgnoreQueryFilters()
            .Where(category => category.HouseholdId == db_context.HouseholdId && category.IsSystem)
            .Include(category => category.Fields)
            .ToDictionaryAsync(category => category.Name, StringComparer.OrdinalIgnoreCase, cancellation_token);

        foreach (var definition in definitions)
        {
            if (!existing_categories.TryGetValue(definition.Name, out var category))
            {
                category = Category.Create(db_context.HouseholdId, definition.Name, definition.Icon, definition.Color, true, 14).Value!;
                db_context.Categories.Add(category);
                await db_context.SaveChangesAsync(cancellation_token);
                existing_categories[definition.Name] = category;
            }

            AddMissingFields(db_context, category, definition.Fields);
        }

        await db_context.SaveChangesAsync(cancellation_token);
    }

    private static void AddMissingFields(AppDbContext db_context, Category category, IReadOnlyList<CategoryFieldDefinition> fields)
    {
        var existing_keys = category.Fields.Select(field => field.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sort_order = category.Fields.Count;

        foreach (var field in fields)
        {
            if (existing_keys.Contains(field.Key))
            {
                continue;
            }

            var field_result = category.AddField(field.Key, field.Label, field.DataType, false, null, sort_order++);
            if (field_result.IsSuccess)
            {
                db_context.CategoryFields.Add(field_result.Value!);
            }
        }
    }

    private sealed record CategoryDefinition(string Name, string Icon, string Color, IReadOnlyList<CategoryFieldDefinition> Fields);

    private sealed record CategoryFieldDefinition(string Key, string Label, CategoryFieldDataType DataType);
}
