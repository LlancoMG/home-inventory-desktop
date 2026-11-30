using HomeInventory.Domain.Stock;

namespace HomeInventory.Domain.Tests.Stock;

public sealed class StockMovementTests
{
    private static readonly Guid household_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000001");

    [Fact]
    public void Create_TransferWithDifferentSpaces_CreatesImmutableMovement()
    {
        var source_space_id = Guid.NewGuid();
        var destination_space_id = Guid.NewGuid();
        var result = StockMovement.Create(
            household_id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            StockMovementType.Transfer,
            2,
            source_space_id,
            destination_space_id,
            " traslado ",
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            " device-1 ");

        Assert.True(result.IsSuccess);
        Assert.Equal("traslado", result.Value!.Reason);
        Assert.Equal("device-1", result.Value.DeviceId);
        Assert.Equal(source_space_id, result.Value.FromSpaceId);
        Assert.Equal(destination_space_id, result.Value.ToSpaceId);
    }

    [Fact]
    public void Create_ZeroQuantity_ReturnsFailure()
    {
        var result = StockMovement.Create(
            household_id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            StockMovementType.Adjustment,
            0,
            null,
            null,
            null,
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            null);

        Assert.False(result.IsSuccess);
        Assert.Equal("StockMovement.InvalidQuantity", result.Error!.Code);
    }

    [Fact]
    public void Create_TransferWithSameSpace_ReturnsFailure()
    {
        var space_id = Guid.NewGuid();
        var result = StockMovement.Create(
            household_id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            StockMovementType.Transfer,
            1,
            space_id,
            space_id,
            null,
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            null);

        Assert.False(result.IsSuccess);
        Assert.Equal("StockMovement.InvalidTransfer", result.Error!.Code);
    }

    [Fact]
    public void Create_EntryWithoutDestination_ReturnsFailure()
    {
        var result = StockMovement.Create(
            household_id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            StockMovementType.In,
            1,
            null,
            null,
            null,
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            null);

        Assert.False(result.IsSuccess);
        Assert.Equal("StockMovement.DestinationRequired", result.Error!.Code);
    }

    [Fact]
    public void Create_LoanWithoutSource_ReturnsFailure()
    {
        var result = StockMovement.Create(
            household_id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            StockMovementType.Loan,
            1,
            null,
            null,
            null,
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            null);

        Assert.False(result.IsSuccess);
        Assert.Equal("StockMovement.SourceRequired", result.Error!.Code);
    }

    [Fact]
    public void Create_LoanReturnWithoutDestination_ReturnsFailure()
    {
        var result = StockMovement.Create(
            household_id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            StockMovementType.LoanReturn,
            1,
            null,
            null,
            null,
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            null);

        Assert.False(result.IsSuccess);
        Assert.Equal("StockMovement.DestinationRequired", result.Error!.Code);
    }
}
