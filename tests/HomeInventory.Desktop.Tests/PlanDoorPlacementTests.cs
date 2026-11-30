using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanDoorPlacementTests
{
    [Fact]
    public void Calculate_OnTheTopBorder_ReturnsAValidDoor()
    {
        var room = CreateRoom();

        var placement = PlanDoorPlacementCalculator.Calculate(200, 0, [room], 1, 0, 0);

        Assert.True(placement.IsValid);
        Assert.False(placement.IsInsideRoom);
        Assert.Equal(room.SpaceId, placement.RoomId);
        Assert.NotNull(placement.Target);
        Assert.Equal(-1, placement.Target!.ExistingWallIndex);
        Assert.Equal(80m, placement.Target.DoorWidth);
        Assert.Equal(160m, placement.Target.DoorOffset);
        Assert.Equal(160, placement.Preview.X1);
        Assert.Equal(240, placement.Preview.X2);
        Assert.True(placement.Preview.IsValid);
        Assert.Contains("Puerta de 80 cm", placement.Hint);
    }

    [Fact]
    public void Calculate_InsideTheRoom_ReturnsTheInteriorHint()
    {
        var room = CreateRoom();

        var placement = PlanDoorPlacementCalculator.Calculate(200, 150, [room], 1, 0, 0);

        Assert.False(placement.IsValid);
        Assert.True(placement.IsInsideRoom);
        Assert.Equal(room.SpaceId, placement.RoomId);
        Assert.Null(placement.Target);
        Assert.Contains("interior", placement.Hint, StringComparison.OrdinalIgnoreCase);
        Assert.False(placement.Preview.IsValid);
    }

    [Fact]
    public void Calculate_FarFromEveryRoom_ReturnsTheBorderHint()
    {
        var room = CreateRoom();

        var placement = PlanDoorPlacementCalculator.Calculate(200, -200, [room], 1, 0, 0);

        Assert.False(placement.IsValid);
        Assert.Null(placement.RoomId);
        Assert.Null(placement.Target);
        Assert.Contains("borde", placement.Hint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Calculate_NearTheBorderWithoutTouchingIt_UsesTheSnapMargin()
    {
        var room = CreateRoom();

        var placement = PlanDoorPlacementCalculator.Calculate(200, -10, [room], 1, 0, 0);

        Assert.True(placement.IsValid);
        Assert.NotNull(placement.Target);
        Assert.Equal(160m, placement.Target!.DoorOffset);
    }

    [Fact]
    public void Calculate_WithAShortEdge_RejectsTheDoor()
    {
        var room = CreateRoom(width: 20, depth: 20);

        var placement = PlanDoorPlacementCalculator.Calculate(10, 0, [room], 1, 0, 0);

        Assert.False(placement.IsValid);
        Assert.Contains("corto", placement.Hint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Calculate_TooCloseToTheCorner_RejectsTheDoor()
    {
        var room = CreateRoom();

        var placement = PlanDoorPlacementCalculator.Calculate(5, 0, [room], 1, 0, 0);

        Assert.False(placement.IsValid);
        Assert.Contains("centro", placement.Hint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Calculate_WithAnExistingWall_ReusesItsIndexAndThickness()
    {
        var wall = CreateWall(0, 0, 400, 0, thickness: 12);
        var room = CreateRoom(walls: [wall]);

        var placement = PlanDoorPlacementCalculator.Calculate(200, 0, [room], 1, 0, 0);

        Assert.True(placement.IsValid);
        Assert.NotNull(placement.Target);
        Assert.Equal(0, placement.Target!.ExistingWallIndex);
        Assert.Equal(12m, placement.Target.WallThickness);
        Assert.Equal(250m, placement.Target.WallHeight);
    }

    [Fact]
    public void Calculate_WithAReversedWall_MirrorsTheDoorOffset()
    {
        var wall = CreateWall(400, 0, 0, 0);
        var room = CreateRoom(walls: [wall]);

        var placement = PlanDoorPlacementCalculator.Calculate(120, 0, [room], 1, 0, 0);

        Assert.True(placement.IsValid);
        Assert.NotNull(placement.Target);
        Assert.Equal(0, placement.Target!.ExistingWallIndex);
        Assert.Equal(240m, placement.Target.DoorOffset);
    }

    [Fact]
    public void Calculate_OverlappingAnExistingDoor_RejectsTheDoor()
    {
        var wall = CreateWall(0, 0, 400, 0, doors: [CreateDoor(160, 80)]);
        var room = CreateRoom(walls: [wall]);

        // El puntero queda fuera del hueco (160–240) pero la puerta nueva se
        // solaparía con él, así que se rechaza sin marcar la eliminación.
        var placement = PlanDoorPlacementCalculator.Calculate(250, 0, [room], 1, 0, 0);

        Assert.False(placement.IsValid);
        Assert.Null(placement.Removal);
        Assert.Contains("Ya hay una puerta", placement.Hint);
    }

    [Fact]
    public void Calculate_WithARotatedRoom_PlacesTheDoorOnTheRotatedBorder()
    {
        var room = CreateRoom(
            position_x: 0,
            position_z: 0,
            width: 200,
            depth: 100,
            rotation_y_degrees: 90);

        // El centro del borde superior local (100, 0) queda en (150, 50)
        // después de girar la habitación 90 grados alrededor de su centro.
        var placement = PlanDoorPlacementCalculator.Calculate(150, 50, [room], 1, 0, 0);

        Assert.True(placement.IsValid);
        Assert.NotNull(placement.Target);
        Assert.Equal(60m, placement.Target!.DoorOffset);
        Assert.Equal(150, placement.Preview.X1, 6);
        Assert.Equal(150, placement.Preview.X2, 6);
        Assert.Equal(10, placement.Preview.Y1, 6);
        Assert.Equal(90, placement.Preview.Y2, 6);
    }

    [Fact]
    public void Calculate_WithAPolygonRoom_UsesItsEdges()
    {
        var room = CreateRoom(
            width: 200,
            depth: 100,
            shape_kind: SpaceShapeKind.Polygon,
            shape_points: "0,0;1,0;1,1;0,1");

        var border_placement = PlanDoorPlacementCalculator.Calculate(100, 0, [room], 1, 0, 0);
        var interior_placement = PlanDoorPlacementCalculator.Calculate(100, 50, [room], 1, 0, 0);

        Assert.True(border_placement.IsValid);
        Assert.False(interior_placement.IsValid);
        Assert.True(interior_placement.IsInsideRoom);
    }

    [Fact]
    public void Calculate_WithAnEllipse_RejectsTheManualDoor()
    {
        var room = CreateRoom(
            width: 400,
            depth: 300,
            shape_kind: SpaceShapeKind.Ellipse);

        var placement = PlanDoorPlacementCalculator.Calculate(200, 0, [room], 1, 0, 0);

        Assert.False(placement.IsValid);
        Assert.Null(placement.Target);
        Assert.Contains("rectangulares o poligonales", placement.Hint);
    }

    [Fact]
    public void Calculate_OverAnExistingDoor_ReturnsTheRemoval()
    {
        var wall = CreateWall(0, 0, 400, 0, doors: [CreateDoor(160, 80)]);
        var room = CreateRoom(walls: [wall]);

        var placement = PlanDoorPlacementCalculator.Calculate(200, 0, [room], 1, 0, 0);

        Assert.True(placement.IsValid);
        Assert.True(placement.Preview.IsValid);
        Assert.Null(placement.Target);
        Assert.NotNull(placement.Removal);
        Assert.Equal(0, placement.Removal!.ExistingWallIndex);
        Assert.Equal(0, placement.Removal.DoorIndex);
        Assert.Equal(80m, placement.Removal.DoorWidth);
        Assert.Contains("eliminarla", placement.Hint);
    }

    [Fact]
    public void Calculate_OverAReversedWallDoor_MapsThePreviewToTheBorder()
    {
        var wall = CreateWall(400, 0, 0, 0, doors: [CreateDoor(160, 80)]);
        var room = CreateRoom(walls: [wall]);

        var placement = PlanDoorPlacementCalculator.Calculate(200, 0, [room], 1, 0, 0);

        Assert.True(placement.IsValid);
        Assert.NotNull(placement.Removal);
        Assert.Equal(0, placement.Removal!.DoorIndex);
        Assert.Equal(160, placement.Preview.X1, 6);
        Assert.Equal(240, placement.Preview.X2, 6);
    }

    [Fact]
    public void Calculate_NearAnExistingDoor_ButOutsideItsSpan_PlacesANewDoor()
    {
        var wall = CreateWall(0, 0, 400, 0, doors: [CreateDoor(160, 80)]);
        var room = CreateRoom(walls: [wall]);

        var placement = PlanDoorPlacementCalculator.Calculate(60, 0, [room], 1, 0, 0);

        Assert.True(placement.IsValid);
        Assert.Null(placement.Removal);
        Assert.NotNull(placement.Target);
    }

    [Fact]
    public void Calculate_InsideTheRoom_DoesNotRemoveADoor()
    {
        var wall = CreateWall(0, 0, 400, 0, doors: [CreateDoor(160, 80)]);
        var room = CreateRoom(walls: [wall]);

        var placement = PlanDoorPlacementCalculator.Calculate(200, 40, [room], 1, 0, 0);

        Assert.False(placement.IsValid);
        Assert.Null(placement.Removal);
    }

    [Fact]
    public void Calculate_WithInvalidScale_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlanDoorPlacementCalculator.Calculate(0, 0, [], 0, 0, 0));
    }

    [Fact]
    public void Calculate_WithoutRooms_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            PlanDoorPlacementCalculator.Calculate(0, 0, null!, 1, 0, 0));
    }

    private static PlanDoorRoom CreateRoom(
        decimal position_x = 0,
        decimal position_z = 0,
        decimal width = 400,
        decimal depth = 300,
        decimal rotation_y_degrees = 0,
        SpaceShapeKind shape_kind = SpaceShapeKind.Rectangle,
        string shape_points = "",
        IReadOnlyList<SpaceWallDto>? walls = null) =>
        new(
            Guid.NewGuid(),
            "Cocina",
            SpaceType.Room,
            position_x,
            position_z,
            width,
            depth,
            rotation_y_degrees,
            shape_kind,
            shape_points,
            walls ?? []);

    private static SpaceWallDto CreateWall(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z,
        decimal thickness = 8,
        decimal height = 250,
        IReadOnlyList<SpaceDoorDto>? doors = null) =>
        new(
            Guid.NewGuid(),
            start_x,
            start_z,
            end_x,
            end_z,
            thickness,
            height,
            doors ?? []);

    private static SpaceDoorDto CreateDoor(decimal offset, decimal width) =>
        new(Guid.NewGuid(), offset, width, 210);
}
