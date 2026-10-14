using HomeInventory.Domain.Catalog;

namespace HomeInventory.Domain.Tests.Catalog;

public sealed class CategoryTests
{
    private static readonly Guid household_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000001");

    [Fact]
    public void Create_ValidCategory_CreatesCategory()
    {
        var result = Category.Create(household_id, " Comida ", "food", "#44AA66", true, 14);

        Assert.True(result.IsSuccess);
        Assert.Equal("Comida", result.Value!.Name);
        Assert.Equal(14, result.Value.ExpiryAlertDays);
    }

    [Fact]
    public void Create_NegativeExpiryAlert_ReturnsFailure()
    {
        var result = Category.Create(household_id, "Comida", "food", "#44AA66", false, -1);

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.InvalidExpiryAlert", result.Error!.Code);
    }

    [Fact]
    public void AddField_ChoiceField_NormalizesOptions()
    {
        var category = Category.Create(household_id, "Ropa", "shirt", "#44AA66", false, null).Value!;

        var result = category.AddField("season", "Temporada", CategoryFieldDataType.Choice, true, ["Verano", " verano ", "Invierno"], 0);

        Assert.True(result.IsSuccess);
        Assert.Equal(["Verano", "Invierno"], result.Value!.Options);
        Assert.Single(category.Fields);
    }

    [Fact]
    public void AddField_ChoiceWithoutOptions_ReturnsFailure()
    {
        var category = Category.Create(household_id, "Ropa", "shirt", "#44AA66", false, null).Value!;

        var result = category.AddField("season", "Temporada", CategoryFieldDataType.Choice, true, [], 0);

        Assert.False(result.IsSuccess);
        Assert.Equal("CategoryField.OptionsRequired", result.Error!.Code);
    }

    [Fact]
    public void AddField_DuplicateKey_ReturnsFailure()
    {
        var category = Category.Create(household_id, "Ropa", "shirt", "#44AA66", false, null).Value!;
        category.AddField("size", "Talla", CategoryFieldDataType.Text, true, null, 0);

        var result = category.AddField("SIZE", "Otra talla", CategoryFieldDataType.Text, false, null, 1);

        Assert.False(result.IsSuccess);
        Assert.Equal("CategoryField.DuplicateKey", result.Error!.Code);
        Assert.Single(category.Fields);
    }

    [Fact]
    public void Update_ValidData_UpdatesPropertiesAndIncrementsVersion()
    {
        var category = Category.Create(household_id, "Comida", "food", "#44AA66", false, 14).Value!;
        var original_version = category.Version;

        var result = category.Update("Alimentos", "basket", "#FF5500", 7, DateTimeOffset.UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal("Alimentos", category.Name);
        Assert.Equal("basket", category.Icon);
        Assert.Equal("#FF5500", category.Color);
        Assert.Equal(7, category.ExpiryAlertDays);
        Assert.Equal(original_version + 1, category.Version);
    }

    [Fact]
    public void Update_EmptyName_ReturnsFailure()
    {
        var category = Category.Create(household_id, "Comida", "food", "#44AA66", false, 14).Value!;

        var result = category.Update("  ", "basket", "#FF5500", 7, DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.NameRequired", result.Error!.Code);
    }

    [Fact]
    public void Update_NegativeExpiryAlert_ReturnsFailure()
    {
        var category = Category.Create(household_id, "Comida", "food", "#44AA66", false, 14).Value!;

        var result = category.Update("Comida", "basket", "#FF5500", -5, DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.InvalidExpiryAlert", result.Error!.Code);
    }
}
