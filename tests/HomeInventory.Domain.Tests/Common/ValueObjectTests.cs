using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Common;

public sealed class ValueObjectTests
{
    [Fact]
    public void Dimensions_CreatePositiveValues_ReturnsDimensions()
    {
        var result = Dimensions.Create(120, 80, 60);

        Assert.True(result.IsSuccess);
        Assert.Equal(new Dimensions(120, 80, 60), result.Value);
    }

    [Fact]
    public void Dimensions_CreateZeroValue_ReturnsFailure()
    {
        var result = Dimensions.Create(0, 80, 60);

        Assert.False(result.IsSuccess);
        Assert.Equal("Dimensions.MustBePositive", result.Error!.Code);
    }

    [Fact]
    public void Position_Add_ReturnsAbsoluteSum()
    {
        var result = new Position3D(10, 5, -2).Add(new Position3D(3, 2, 7));

        Assert.Equal(new Position3D(13, 7, 5), result);
    }

    [Fact]
    public void Quantity_CreateNegativeValue_ReturnsFailure()
    {
        var result = Quantity.Create(-1, UnitOfMeasure.Kilogram);

        Assert.False(result.IsSuccess);
        Assert.Equal("Quantity.MustNotBeNegative", result.Error!.Code);
    }

    [Fact]
    public void Quantity_CreateZeroValue_PreservesUnit()
    {
        var result = Quantity.Create(0, UnitOfMeasure.Package);

        Assert.True(result.IsSuccess);
        Assert.Equal(UnitOfMeasure.Package, result.Value!.Unit);
    }
}
