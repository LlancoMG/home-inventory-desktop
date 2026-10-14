using HomeInventory.Domain.Items;
using HomeInventory.Domain.Stock;

namespace HomeInventory.Domain.Tests.Items;

public sealed class ItemTests
{
    private static readonly Guid household_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000001");

    [Fact]
    public void Create_ValidItem_CreatesFirstLotForItem()
    {
        var category_id = Guid.NewGuid();
        var space_id = Guid.NewGuid();
        var result = Item.Create(
            household_id,
            category_id,
            " Leche ",
            " Entera ",
            UnitOfMeasure.Liter,
            2,
            space_id,
            6,
            new DateOnly(2026, 11, 1),
            " 779123 ",
            " Marca ",
            new Dictionary<string, string> { ["origin"] = "local" });

        Assert.True(result.IsSuccess);
        Assert.Equal("Leche", result.Value!.Item.Name);
        Assert.Equal("Marca", result.Value.Item.Brand);
        Assert.Equal(category_id, result.Value.Item.CategoryId);
        Assert.Equal(result.Value.Item.Id, result.Value.FirstLot.ItemId);
        Assert.Equal(space_id, result.Value.FirstLot.SpaceId);
        Assert.Equal(6, result.Value.FirstLot.Quantity);
        Assert.Equal(StockLotStatus.Active, result.Value.FirstLot.Status);
    }

    [Fact]
    public void Create_NegativeInitialStock_ReturnsFailure()
    {
        var result = Item.Create(
            household_id,
            Guid.NewGuid(),
            "Leche",
            string.Empty,
            UnitOfMeasure.Liter,
            0,
            Guid.NewGuid(),
            -1,
            null,
            null,
            null,
            null);

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.InvalidStock", result.Error!.Code);
    }

    [Fact]
    public void Create_EmptyName_ReturnsFailure()
    {
        var result = Item.Create(
            household_id,
            Guid.NewGuid(),
            " ",
            string.Empty,
            UnitOfMeasure.Unit,
            0,
            Guid.NewGuid(),
            1,
            null,
            null,
            null,
            null);

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.NameRequired", result.Error!.Code);
    }

    [Fact]
    public void Create_MissingSpace_ReturnsFailure()
    {
        var result = Item.Create(
            household_id,
            Guid.NewGuid(),
            "Taladro",
            string.Empty,
            UnitOfMeasure.Unit,
            0,
            Guid.Empty,
            1,
            null,
            null,
            null,
            null);

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.InvalidOwner", result.Error!.Code);
    }
}
