using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class SpaceContentRowViewModelTests
{
    private static readonly DateOnly today = new(2026, 11, 16);

    [Fact]
    public void ForSpace_MapsTypeAndLocation()
    {
        var space = CreateSpace(SpaceType.Furniture, "Alacena");

        var row = SpaceContentRowViewModel.ForSpace(space, "Cocina", "Casa › Cocina");

        Assert.Equal(space.Id, row.SpaceId);
        Assert.Null(row.ItemId);
        Assert.False(row.IsItem);
        Assert.Equal("Alacena", row.Name);
        Assert.Equal("Mueble", row.TypeLabel);
        Assert.Equal("—", row.QuantityLabel);
        Assert.Equal("Casa › Cocina", row.LocationLabel);
        Assert.Equal("—", row.StatusLabel);
        Assert.Equal("Cocina", row.SpaceName);
    }

    [Fact]
    public void ForItem_GroupsTheLotsOfTheSameItem()
    {
        var lots = new[]
        {
            CreateLot(quantity: 2, unit: "Kilogram"),
            CreateLot(quantity: 3, unit: "Kilogram")
        };

        var row = SpaceContentRowViewModel.ForItem(
            lots[0].ItemId,
            "Arroz",
            lots,
            "Alacena",
            "Casa › Cocina › Alacena",
            today);

        Assert.Null(row.SpaceId);
        Assert.Equal(lots[0].ItemId, row.ItemId);
        Assert.True(row.IsItem);
        Assert.Equal("Arroz", row.Name);
        Assert.Equal("Artículo", row.TypeLabel);
        Assert.Equal("5 kg", row.QuantityLabel);
        Assert.Equal("Disponible", row.StatusLabel);
        Assert.Equal("Alacena", row.SpaceName);
    }

    [Fact]
    public void ForItem_WithExpiredLot_MarksTheRowAsExpired()
    {
        var lots = new[]
        {
            CreateLot(expiry_date: today.AddDays(-1)),
            CreateLot(expiry_date: today.AddDays(3))
        };

        var row = SpaceContentRowViewModel.ForItem(
            lots[0].ItemId,
            "Leche",
            lots,
            "Alacena",
            "Cocina",
            today);

        Assert.Equal("Vencido", row.StatusLabel);
    }

    [Fact]
    public void ForItem_WithLotExpiringSoon_MarksTheRowAsExpiringSoon()
    {
        var lot = CreateLot(expiry_date: today.AddDays(3));

        var row = SpaceContentRowViewModel.ForItem(
            lot.ItemId,
            "Yogur",
            [lot],
            "Alacena",
            "Cocina",
            today);

        Assert.Equal("Por vencer", row.StatusLabel);
    }

    [Fact]
    public void ForItem_WithoutUnit_OmitsTheUnitSuffix()
    {
        var lot = CreateLot(quantity: 2, unit: string.Empty);

        var row = SpaceContentRowViewModel.ForItem(
            lot.ItemId,
            "Tornillos",
            [lot],
            "Caja",
            "Cocina",
            today);

        Assert.Equal("2", row.QuantityLabel);
    }

    [Fact]
    public void ForItem_WithUnknownUnit_KeepsTheRawUnit()
    {
        var lot = CreateLot(quantity: 2, unit: "Caja");

        var row = SpaceContentRowViewModel.ForItem(
            lot.ItemId,
            "Tornillos",
            [lot],
            "Caja",
            "Cocina",
            today);

        Assert.Equal("2 Caja", row.QuantityLabel);
    }

    [Fact]
    public void AccessibleName_IncludesEveryColumn()
    {
        var lot = CreateLot(quantity: 2, unit: "Kilogram");

        var row = SpaceContentRowViewModel.ForItem(
            lot.ItemId,
            "Arroz",
            [lot],
            "Alacena",
            "Casa › Cocina › Alacena",
            today);

        Assert.Equal(
            "Arroz, Artículo, 2 kg, Casa › Cocina › Alacena, Disponible",
            row.AccessibleName);
    }

    private static SpaceStockLotDto CreateLot(
        decimal quantity = 1,
        string unit = "Unit",
        DateOnly? expiry_date = null) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Artículo",
            quantity,
            unit,
            expiry_date,
            "Active");

    private static SpaceDto CreateSpace(SpaceType type, string name) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            type,
            name,
            string.Empty,
            0,
            0,
            0,
            100,
            80,
            60,
            0,
            "#4466AA",
            0,
            1);
}
