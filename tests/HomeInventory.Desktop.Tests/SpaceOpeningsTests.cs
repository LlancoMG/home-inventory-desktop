using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class SpaceOpeningsTests
{
    [Fact]
    public void PlanOpenings_Build_MapsWallsAndDoorLeavesToPixels()
    {
        var wall = CreateWall(0, 0, 400, 0, doors: [CreateDoor(100, 90, 200)]);

        var geometry = PlanOpeningsBuilder.Build([wall], scale: 0.5, origin_x: 10, origin_y: 10);

        Assert.Equal(2, geometry.Walls.Count);
        Assert.Equal(10, geometry.Walls[0].X1);
        Assert.Equal(10, geometry.Walls[0].Y1);
        Assert.Equal(60, geometry.Walls[0].X2);
        Assert.Equal(10, geometry.Walls[0].Y2);
        Assert.Equal(4, geometry.Walls[0].Thickness);
        Assert.Equal(105, geometry.Walls[1].X1);
        Assert.Equal(210, geometry.Walls[1].X2);

        var leaf = Assert.Single(geometry.Doors);
        Assert.Equal(60, leaf.X1);
        Assert.Equal(10, leaf.Y1);
        Assert.Equal(60, leaf.X2);
        Assert.Equal(55, leaf.Y2);
    }

    [Fact]
    public void PlanOpenings_Build_UsesAVisibleMinimumThickness()
    {
        var wall = CreateWall(0, 0, 200, 0, thickness: 2);

        var geometry = PlanOpeningsBuilder.Build([wall], scale: 0.25);

        Assert.Equal(PlanOpeningsBuilder.minimum_thickness_pixels, geometry.Walls[0].Thickness);
    }

    [Fact]
    public void PlanOpenings_Build_WithInvalidScale_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlanOpeningsBuilder.Build([], scale: 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlanRoomBoundaryBuilder_RemovesDoorAndOpeningFromBothAdjacentRooms(bool is_opening)
    {
        var wall = CreateWall(
            400,
            50,
            400,
            250,
            doors: [CreateDoor(80, 80, 210, is_opening)]);
        var first_room = CreateBoundaryRoom(0, 0, 400, 300, [wall]);
        var adjacent_room = CreateBoundaryRoom(400, 0, 300, 300, []);
        var rooms = new[] { first_room, adjacent_room };

        var first_boundary = PlanRoomBoundaryBuilder.BuildSegments(first_room, rooms, scale: 1);
        var adjacent_boundary = PlanRoomBoundaryBuilder.BuildSegments(adjacent_room, rooms, scale: 1);

        AssertVerticalSegments(first_boundary, x: 400, (0, 130), (210, 300));
        AssertVerticalSegments(adjacent_boundary, x: 0, (0, 130), (210, 300));
    }

    [Fact]
    public void PlanRoomBoundaryBuilder_DoesNotCutABorderThatDoesNotTouchTheOpening()
    {
        var wall = CreateWall(
            400,
            50,
            400,
            250,
            doors: [CreateDoor(80, 80, 210)]);
        var first_room = CreateBoundaryRoom(0, 0, 400, 300, [wall]);
        var separate_room = CreateBoundaryRoom(410, 0, 300, 300, []);

        var boundary = PlanRoomBoundaryBuilder.BuildSegments(separate_room, [first_room, separate_room], scale: 1);

        Assert.Equal(4, boundary.Count);
    }

    [Fact]
    public void PlanRoomBoundaryBuilder_CutsTheApproximatePerimeterOfAnEllipse()
    {
        var next_angle = 2 * Math.PI / 44;
        var wall = CreateWall(
            400,
            150,
            (decimal)(200 + (200 * Math.Cos(next_angle))),
            (decimal)(150 + (150 * Math.Sin(next_angle))),
            doors: [CreateDoor(5, 10, 210)]);
        var room = CreateBoundaryRoom(0, 0, 400, 300, [wall]) with
        {
            ShapeKind = SpaceShapeKind.Ellipse
        };

        var boundary = PlanRoomBoundaryBuilder.BuildSegments(room, [room], scale: 1);
        var full_boundary = PlanRoomBoundaryBuilder.BuildSegments(
            room with { Walls = [] },
            [room with { Walls = [] }],
            scale: 1);
        var removed_length = full_boundary.Sum(Length) - boundary.Sum(Length);

        Assert.True(removed_length > 8);
    }

    [Fact]
    public void SolidSegments_MergeOverlappingDoors()
    {
        var wall = CreateWall(
            0,
            0,
            400,
            0,
            doors: [CreateDoor(100, 90, 200), CreateDoor(150, 90, 200)]);

        var segments = SpaceOpeningGeometry.GetSolidSegments(wall);

        Assert.Equal(2, segments.Count);
        Assert.Equal((0m, 100m), segments[0]);
        Assert.Equal((240m, 400m), segments[1]);
    }

    [Fact]
    public void SolidSegments_WithoutDoors_ReturnsTheWholeWall()
    {
        var wall = CreateWall(0, 0, 300, 0);

        var segments = SpaceOpeningGeometry.GetSolidSegments(wall);

        Assert.Equal(new (decimal Start, decimal End)[] { (0m, 300m) }, segments);
    }

    [Fact]
    public void PointAt_InterpolatesAlongTheWall()
    {
        var wall = CreateWall(100, 200, 500, 200);

        var point = SpaceOpeningGeometry.PointAt(wall, 200);

        Assert.Equal(300, point.X);
        Assert.Equal(200, point.Z);
    }

    [Fact]
    public void Scene3D_UsesThePersistedWallsInsteadOfTheReferenceOnes()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250);
        var wall = CreateWall(0, 150, 400, 150, thickness: 10, height: 250, doors: [CreateDoor(100, 90, 200)]);

        var boxes = Scene3DWallPlanner.Build(viewed, [wall]);

        Assert.Equal(4, boxes.Count);
        Assert.Equal(50, boxes[0].CenterX, precision: 6);
        Assert.Equal(150, boxes[0].CenterZ, precision: 6);
        Assert.Equal(100, boxes[0].Width, precision: 6);
        Assert.Equal(
            250 + Scene3DWallPlanner.surface_overlap_centimeters,
            boxes[0].Height,
            precision: 6);
        Assert.Equal(10, boxes[0].Depth, precision: 6);
        Assert.Equal(295, boxes[1].CenterX, precision: 6);
        Assert.Equal(210, boxes[1].Width, precision: 6);

        var lintel = boxes[2];
        Assert.Equal(145, lintel.CenterX, precision: 6);
        Assert.Equal(224.75, lintel.CenterY, precision: 6);
        Assert.Equal(50.5, lintel.Height, precision: 6);

        var leaf = boxes[3];
        Assert.Equal(145, leaf.CenterX, precision: 6);
        Assert.Equal(100, leaf.CenterY, precision: 6);
        Assert.Equal(91, leaf.Width, precision: 6);
        Assert.Equal(201, leaf.Height, precision: 6);
        Assert.Equal(Scene3DWallPlanner.door_color, leaf.Color);
    }

    [Fact]
    public void Scene3D_WithoutPersistedWalls_DrawsNothing()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250);

        var boxes = Scene3DWallPlanner.Build(viewed, []);

        Assert.Empty(boxes);
    }

    [Fact]
    public void Scene3D_RotatesThePersistedWallsWithTheSpace()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250, rotation_y_degrees: 90);
        var wall = CreateWall(0, 0, 400, 0, thickness: 10, height: 250);

        var boxes = Scene3DWallPlanner.Build(viewed, [wall]);

        var box = Assert.Single(boxes);
        Assert.Equal(50, box.CenterX, precision: 6);
        Assert.Equal(150, box.CenterZ, precision: 6);
        Assert.Equal(90, box.RotationYDegrees, precision: 6);
    }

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

    private static PlanDoorRoom CreateBoundaryRoom(
        decimal position_x,
        decimal position_z,
        decimal width,
        decimal depth,
        IReadOnlyList<SpaceWallDto> walls) =>
        new(
            Guid.NewGuid(),
            "Habitación",
            SpaceType.Room,
            position_x,
            position_z,
            width,
            depth,
            0,
            SpaceShapeKind.Rectangle,
            string.Empty,
            walls);

    private static void AssertVerticalSegments(
        IReadOnlyList<PlanBoundarySegment> segments,
        double x,
        params (double Start, double End)[] expected)
    {
        var actual = segments
            .Where(segment => segment.X1 == x && segment.X2 == x)
            .Select(segment => (Start: Math.Min(segment.Y1, segment.Y2), End: Math.Max(segment.Y1, segment.Y2)))
            .OrderBy(segment => segment.Start)
            .ToArray();

        Assert.Equal(expected, actual);
    }

    private static double Length(PlanBoundarySegment segment) =>
        Math.Sqrt(
            Math.Pow(segment.X2 - segment.X1, 2)
            + Math.Pow(segment.Y2 - segment.Y1, 2));

    private static SpaceDoorDto CreateDoor(
        decimal offset,
        decimal width,
        decimal height,
        bool is_opening = false) =>
        new(Guid.NewGuid(), offset, width, height, is_opening);

    private static SpaceLayoutItemDto CreateLayoutItem(
        decimal width,
        decimal depth,
        decimal height,
        decimal rotation_y_degrees = 0) =>
        new(
            Guid.NewGuid(),
            null,
            SpaceType.Room,
            "Sala",
            "#4466AA",
            0,
            0,
            0,
            width,
            height,
            depth,
            rotation_y_degrees);
}
