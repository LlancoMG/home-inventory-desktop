using HomeInventory.Domain.Stock;

namespace HomeInventory.Domain.Tests.Stock;

public sealed class StockLotTests
{
    private static readonly Guid household_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000001");

    [Fact]
    public void Create_NegativeQuantity_ReturnsFailure()
    {
        var result = StockLot.Create(household_id, Guid.NewGuid(), Guid.NewGuid(), -1, null);

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.QuantityNegative", result.Error!.Code);
    }

    [Fact]
    public void Create_ZeroQuantity_CreatesDepletedLot()
    {
        var lot = StockLot.Create(household_id, Guid.NewGuid(), Guid.NewGuid(), 0, null).Value!;

        Assert.Equal(StockLotStatus.Depleted, lot.Status);
    }

    [Fact]
    public void Adjust_BelowZero_ReturnsFailureWithoutMutation()
    {
        var lot = StockLot.Create(household_id, Guid.NewGuid(), Guid.NewGuid(), 2, null).Value!;

        var result = lot.Adjust(-3, DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal(2, lot.Quantity);
        Assert.Equal(StockLotStatus.Active, lot.Status);
    }

    [Fact]
    public void AdjustToZero_MarksLotAsDepleted()
    {
        var lot = StockLot.Create(household_id, Guid.NewGuid(), Guid.NewGuid(), 2, null).Value!;

        var result = lot.Adjust(-2, DateTimeOffset.UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, lot.Quantity);
        Assert.Equal(StockLotStatus.Depleted, lot.Status);
    }

    [Fact]
    public void Transfer_InvalidQuantity_ReturnsFailureWithoutMutation()
    {
        var source_space_id = Guid.NewGuid();
        var lot = StockLot.Create(household_id, Guid.NewGuid(), source_space_id, 2, null).Value!;

        var result = lot.TransferPartiallyTo(Guid.NewGuid(), 3, DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal(source_space_id, lot.SpaceId);
        Assert.Equal(2, lot.Quantity);
    }

    [Fact]
    public void Transfer_PartialQuantity_SplitsSourceAndDestinationLots()
    {
        var source_space_id = Guid.NewGuid();
        var destination_space_id = Guid.NewGuid();
        var lot = StockLot.Create(household_id, Guid.NewGuid(), source_space_id, 5, null).Value!;

        var result = lot.TransferPartiallyTo(destination_space_id, 3, DateTimeOffset.UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(source_space_id, result.Value!.SourceLot.SpaceId);
        Assert.Equal(2, result.Value.SourceLot.Quantity);
        Assert.Equal(destination_space_id, result.Value.DestinationLot.SpaceId);
        Assert.Equal(3, result.Value.DestinationLot.Quantity);
        Assert.Equal(lot.ItemId, result.Value.DestinationLot.ItemId);
    }

    [Fact]
    public void Transfer_FullQuantity_DepletesSourceAndCreatesDestinationLot()
    {
        var destination_space_id = Guid.NewGuid();
        var lot = StockLot.Create(household_id, Guid.NewGuid(), Guid.NewGuid(), 3, null).Value!;

        var result = lot.TransferPartiallyTo(destination_space_id, 3, DateTimeOffset.UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(StockLotStatus.Depleted, result.Value!.SourceLot.Status);
        Assert.Equal(destination_space_id, result.Value.DestinationLot.SpaceId);
        Assert.Equal(StockLotStatus.Active, result.Value.DestinationLot.Status);
    }

    [Fact]
    public void MergeFrom_SameItemSpaceAndExpiry_CombinesQuantities()
    {
        var space_id = Guid.NewGuid();
        var item_id = Guid.NewGuid();
        var expiry_date = new DateOnly(2026, 12, 1);
        var target_lot = StockLot.Create(household_id, item_id, space_id, 2, expiry_date).Value!;
        var source_lot = StockLot.Create(household_id, item_id, space_id, 3, expiry_date).Value!;

        var result = target_lot.MergeFrom(source_lot, DateTimeOffset.UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(5, target_lot.Quantity);
        Assert.Equal(0, source_lot.Quantity);
        Assert.Equal(StockLotStatus.Depleted, source_lot.Status);
    }

    [Fact]
    public void MergeFrom_DifferentExpiry_ReturnsFailureWithoutMutation()
    {
        var space_id = Guid.NewGuid();
        var item_id = Guid.NewGuid();
        var target_lot = StockLot.Create(household_id, item_id, space_id, 2, new DateOnly(2026, 12, 1)).Value!;
        var source_lot = StockLot.Create(household_id, item_id, space_id, 3, new DateOnly(2027, 1, 1)).Value!;

        var result = target_lot.MergeFrom(source_lot, DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal(2, target_lot.Quantity);
        Assert.Equal(3, source_lot.Quantity);
    }
}
