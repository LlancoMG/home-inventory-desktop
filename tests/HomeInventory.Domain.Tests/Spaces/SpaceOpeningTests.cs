using HomeInventory.Domain.Spaces;

namespace HomeInventory.Domain.Tests.Spaces;

public sealed class SpaceOpeningTests
{
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _space_id = Guid.NewGuid();

    [Fact]
    public void CreateWall_WithValidMeasures_Succeeds()
    {
        var result = SpaceWall.Create(
            _household_id,
            _space_id,
            0,
            0,
            300,
            400,
            8,
            250,
            sort_order: 3);

        Assert.True(result.IsSuccess);
        var wall = result.Value!;
        Assert.Equal(_household_id, wall.HouseholdId);
        Assert.Equal(_space_id, wall.SpaceId);
        Assert.Equal(8, wall.Thickness);
        Assert.Equal(250, wall.Height);
        Assert.Equal(3, wall.SortOrder);
        Assert.Equal(500, wall.LengthCentimeters);
    }

    [Fact]
    public void CreateWall_WithoutHousehold_Fails()
    {
        var result = SpaceWall.Create(Guid.Empty, _space_id, 0, 0, 300, 0, 8, 250);

        Assert.False(result.IsSuccess);
        Assert.Equal("SpaceWall.HouseholdRequired", result.Error!.Code);
    }

    [Fact]
    public void CreateWall_WithoutSpace_Fails()
    {
        var result = SpaceWall.Create(_household_id, Guid.Empty, 0, 0, 300, 0, 8, 250);

        Assert.False(result.IsSuccess);
        Assert.Equal("SpaceWall.SpaceRequired", result.Error!.Code);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 8, 250, "SpaceWall.InvalidLength")]
    [InlineData(0, 0, 200000, 0, 8, 250, "SpaceWall.InvalidLength")]
    [InlineData(0, 0, 300, 0, 0, 250, "SpaceWall.InvalidThickness")]
    [InlineData(0, 0, 300, 0, 500, 250, "SpaceWall.InvalidThickness")]
    [InlineData(0, 0, 300, 0, 8, 0, "SpaceWall.InvalidHeight")]
    [InlineData(0, 0, 300, 0, 8, 5000, "SpaceWall.InvalidHeight")]
    public void CreateWall_WithInvalidMeasures_Fails(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z,
        decimal thickness,
        decimal height,
        string expected_code)
    {
        var result = SpaceWall.Create(
            _household_id,
            _space_id,
            start_x,
            start_z,
            end_x,
            end_z,
            thickness,
            height);

        Assert.False(result.IsSuccess);
        Assert.Equal(expected_code, result.Error!.Code);
    }

    [Fact]
    public void CreateDoor_InsideTheWall_Succeeds()
    {
        var wall = CreateWall();

        var result = SpaceDoor.Create(_household_id, wall, 100, 90, 200);

        Assert.True(result.IsSuccess);
        var door = result.Value!;
        Assert.Equal(wall.Id, door.WallId);
        Assert.Equal(100, door.OffsetCentimeters);
        Assert.Equal(90, door.Width);
        Assert.Equal(200, door.Height);
    }

    [Fact]
    public void CreateDoor_AtTheVeryEndOfTheWall_SucceedsWithinTolerance()
    {
        var wall = CreateWall();

        var result = SpaceDoor.Create(_household_id, wall, 220, 80, 200);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void CreateDoor_WithoutHousehold_Fails()
    {
        var wall = CreateWall();

        var result = SpaceDoor.Create(Guid.Empty, wall, 0, 90, 200);

        Assert.False(result.IsSuccess);
        Assert.Equal("SpaceDoor.HouseholdRequired", result.Error!.Code);
    }

    [Theory]
    [InlineData(-10, 90, 200, "SpaceDoor.InvalidOffset")]
    [InlineData(0, 0, 200, "SpaceDoor.InvalidWidth")]
    [InlineData(0, 900, 200, "SpaceDoor.InvalidWidth")]
    [InlineData(0, 90, 0, "SpaceDoor.InvalidHeight")]
    [InlineData(0, 90, 400, "SpaceDoor.InvalidHeight")]
    [InlineData(250, 90, 200, "SpaceDoor.OutsideWall")]
    public void CreateDoor_WithInvalidMeasures_Fails(
        decimal offset,
        decimal width,
        decimal height,
        string expected_code)
    {
        var wall = CreateWall();

        var result = SpaceDoor.Create(_household_id, wall, offset, width, height);

        Assert.False(result.IsSuccess);
        Assert.Equal(expected_code, result.Error!.Code);
    }

    [Theory]
    [InlineData(0, 0, 300, 400, 500)]
    [InlineData(0, 0, 300, 0, 300)]
    [InlineData(100, 100, 100, 100, 0)]
    public void CalculateLength_ReturnsTheEuclideanDistance(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z,
        decimal expected)
    {
        Assert.Equal(
            expected,
            SpaceOpeningRules.CalculateLength(start_x, start_z, end_x, end_z));
    }

    private SpaceWall CreateWall() =>
        SpaceWall.Create(_household_id, _space_id, 0, 0, 300, 0, 8, 250).Value!;
}
