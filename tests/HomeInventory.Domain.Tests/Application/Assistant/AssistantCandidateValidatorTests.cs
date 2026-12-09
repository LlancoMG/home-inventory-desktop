using HomeInventory.Application.Assistant;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantCandidateValidatorTests
{
    private static IReadOnlyList<AssistantCategoryOption> CreateCategories() =>
    [
        new(Guid.NewGuid(), "Comida")
        {
            Fields =
            [
                new("brand", "Marca", CategoryFieldDataType.Text, []),
                new("expiry_hint", "Vencimiento", CategoryFieldDataType.Date, []),
                new("kcal", "Calorías", CategoryFieldDataType.Number, []),
                new("organic", "Orgánico", CategoryFieldDataType.Boolean, []),
                new("storage", "Conservación", CategoryFieldDataType.Choice, ["Ambiente", "Heladera", "Freezer"])
            ]
        },
        new(Guid.NewGuid(), "Herramientas"),
        new(Guid.NewGuid(), "Otros")
    ];

    [Fact]
    public void Validate_NoCategories_ReturnsValidationError()
    {
        var analysis = new AssistantPhotoAnalysis([
            new AssistantDetectedItem("Leche", "Comida", null, 1m, "liter", Confidence: 0.9m)
        ]);

        var result = AssistantCandidateValidator.Validate(analysis, []);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.NoCategoriesAvailable", result.Error!.Code);
    }

    [Fact]
    public void Validate_ValidItemWithSynonymsAndAllowedAttributes_NormalizesCorrectly()
    {
        var categories = CreateCategories();
        var analysis = new AssistantPhotoAnalysis([
            new AssistantDetectedItem(
                "  Leche entera  ",
                "comida",
                "  La Serenísima ",
                2m,
                "litros",
                new DateOnly(2026, 12, 31),
                " 7790-89500-1234 ",
                new Dictionary<string, string>
                {
                    ["Conservación"] = "heladera",
                    ["Calorías"] = "120,5",
                    ["Orgánico"] = "sí",
                    ["campo_inventado"] = "ignorar"
                },
                0.92m)
        ]);

        var result = AssistantCandidateValidator.Validate(analysis, categories);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!);
        Assert.Equal("Leche entera", item.Name);
        Assert.Equal("Comida", item.CategoryName);
        Assert.Equal(categories[0].CategoryId, item.CategoryId);
        Assert.Equal(2m, item.Quantity);
        Assert.Equal(UnitOfMeasure.Liter, item.Unit);
        Assert.Equal("La Serenísima", item.Brand);
        Assert.Equal("7790895001234", item.Barcode);
        Assert.Equal(new DateOnly(2026, 12, 31), item.ExpiryDate);
        Assert.False(item.IsEstimated);
        Assert.NotNull(item.Attributes);
        Assert.Equal("Heladera", item.Attributes!["storage"]);
        Assert.Equal("120.5", item.Attributes["kcal"]);
        Assert.Equal("true", item.Attributes["organic"]);
        Assert.False(item.Attributes.ContainsKey("campo_inventado"));
    }

    [Fact]
    public void Validate_DoubtfulOrOutOfRangeFields_MarksEstimatedAndFallsBackToOtros()
    {
        var categories = CreateCategories();
        var analysis = new AssistantPhotoAnalysis([
            new AssistantDetectedItem(
                "Objeto raro",
                "Categoría Inexistente",
                null,
                null,
                "desconocida",
                new DateOnly(1800, 1, 1),
                "123",
                Confidence: 0.5m),
            new AssistantDetectedItem(
                "   ",
                "Comida",
                null,
                1m,
                "unit",
                Confidence: 0.9m)
        ]);

        var result = AssistantCandidateValidator.Validate(analysis, categories);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!);
        Assert.Equal("Otros", item.CategoryName);
        Assert.Equal(categories[2].CategoryId, item.CategoryId);
        Assert.Equal(1m, item.Quantity);
        Assert.Equal(UnitOfMeasure.Unit, item.Unit);
        Assert.Null(item.ExpiryDate);
        Assert.Null(item.Barcode);
        Assert.True(item.IsEstimated);
    }

    [Fact]
    public void Validate_QuantityBoundsAndMoreThanTenItems_ClampsAndLimits()
    {
        var categories = CreateCategories();
        var items = Enumerable.Range(1, 12)
            .Select(index => new AssistantDetectedItem(
                $"Producto {index}",
                "Comida",
                null,
                index == 1 ? 15000m : 0.01m,
                "kg",
                Confidence: 0.95m))
            .ToArray();

        var result = AssistantCandidateValidator.Validate(
            new AssistantPhotoAnalysis(items),
            categories);

        Assert.True(result.IsSuccess);
        Assert.Equal(AssistantConversation.maximum_items, result.Value!.Count);
        Assert.Equal(AssistantCandidateValidator.maximum_quantity, result.Value[0].Quantity);
        Assert.True(result.Value[0].IsEstimated);
        Assert.Equal(AssistantCandidateValidator.minimum_quantity, result.Value[1].Quantity);
        Assert.True(result.Value[1].IsEstimated);
    }
}
