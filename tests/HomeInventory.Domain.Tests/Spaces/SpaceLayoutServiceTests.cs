using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Domain.Tests.Spaces;

public sealed class SpaceLayoutServiceTests
{
    private static readonly Guid household_id = Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000001");

    [Fact]
    public void CalculateAbsolutePositions_SumsLocalPositionsThroughHierarchy()
    {
        var home = Space.Create(household_id, SpaceType.Home, "Casa", null, null).Value!;
        var room = Space.Create(household_id, SpaceType.Room, "Cocina", SpaceType.Home, home.Id).Value!;
        var furniture = Space.Create(household_id, SpaceType.Furniture, "Despensa", SpaceType.Room, room.Id).Value!;
        var dimensions = Dimensions.Create(100, 100, 100).Value!;
        home.UpdateLayout(new Position3D(10, 0, 5), dimensions, 0, "#111111", DateTimeOffset.UtcNow);
        room.UpdateLayout(new Position3D(4, 2, 3), dimensions, 0, "#222222", DateTimeOffset.UtcNow);
        furniture.UpdateLayout(new Position3D(1, 1, 2), dimensions, 0, "#333333", DateTimeOffset.UtcNow);

        var result = new SpaceLayoutService().CalculateAbsolutePositions([home, room, furniture]);

        Assert.True(result.IsSuccess);
        var furniture_layout = result.Value!.Single(layout => layout.Space.Id == furniture.Id);
        Assert.Equal(new Position3D(15, 3, 10), furniture_layout.AbsolutePosition);
    }

    [Fact]
    public void CalculateAbsolutePositions_MissingParent_ReturnsFailure()
    {
        var room = Space.Create(household_id, SpaceType.Room, "Cocina", SpaceType.Home, Guid.NewGuid()).Value!;

        var result = new SpaceLayoutService().CalculateAbsolutePositions([room]);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.ParentNotFound", result.Error!.Code);
    }

    [Fact]
    public void UpdateLayout_InvalidRotation_ReturnsFailureWithoutMutation()
    {
        var space = Space.Create(household_id, SpaceType.Home, "Casa", null, null).Value!;
        var original_position = space.Position;
        var dimensions = Dimensions.Create(100, 100, 100).Value!;

        var result = space.UpdateLayout(new Position3D(2, 3, 4), dimensions, 360, "#111111", DateTimeOffset.UtcNow);

        Assert.False(result.IsSuccess);
        Assert.Equal(original_position, space.Position);
    }
}
