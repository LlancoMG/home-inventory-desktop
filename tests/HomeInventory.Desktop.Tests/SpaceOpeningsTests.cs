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
        var wall = CreateWall(0, 0, 400, 0, thickness: 10, height: 250, doors: [CreateDoor(100, 90, 200)]);

        var boxes = Scene3DWallPlanner.Build(viewed, [wall]);

        Assert.Equal(4, boxes.Count);
        Assert.Equal(50, boxes[0].CenterX, precision: 6);
        Assert.Equal(0, boxes[0].CenterZ, precision: 6);
        Assert.Equal(100, boxes[0].Width, precision: 6);
        Assert.Equal(250, boxes[0].Height, precision: 6);
        Assert.Equal(10, boxes[0].Depth, precision: 6);
        Assert.Equal(295, boxes[1].CenterX, precision: 6);
        Assert.Equal(210, boxes[1].Width, precision: 6);

        var lintel = boxes[2];
        Assert.Equal(145, lintel.CenterX, precision: 6);
        Assert.Equal(225, lintel.CenterY, precision: 6);
        Assert.Equal(50, lintel.Height, precision: 6);

        var leaf = boxes[3];
        Assert.Equal(145, leaf.CenterX, precision: 6);
        Assert.Equal(100, leaf.CenterY, precision: 6);
        Assert.Equal(90, leaf.Width, precision: 6);
        Assert.Equal(200, leaf.Height, precision: 6);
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

    private static SpaceDoorDto CreateDoor(decimal offset, decimal width, decimal height) =>
        new(Guid.NewGuid(), offset, width, height);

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
