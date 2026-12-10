using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DWallPlannerTests
{
    [Fact]
    public void Build_WithoutWalls_ReturnsNothing()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250);

        var boxes = Scene3DWallPlanner.Build(viewed, []);

        Assert.Empty(boxes);
    }

    [Fact]
    public void Build_WithABoundaryWallAndADoor_DrawsTheWallAroundTheDoorLeaf()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250);
        var wall = CreateWall(0, 0, 400, 0, thickness: 10, height: 250, doors: [CreateDoor(100, 90, 200)]);

        var boxes = Scene3DWallPlanner.Build(viewed, [wall]);

        // Dos tramos laterales, el dintel y la hoja: la puerta se oculta con
        // su pared, así que el hueco ya no deja una hoja flotando.
        Assert.Equal(4, boxes.Count);
        var leaf = Assert.Single(boxes, box => box.Color == Scene3DWallPlanner.door_color);
        Assert.Equal(Scene3DWallPlanner.door_color, leaf.Color);
        Assert.Equal(145, leaf.CenterX, precision: 6);
        Assert.Equal(100, leaf.CenterY, precision: 6);
        Assert.Equal(
            90 + (Scene3DWallPlanner.surface_overlap_centimeters * 2),
            leaf.Width,
            precision: 6);
        Assert.Equal(
            200 + (Scene3DWallPlanner.surface_overlap_centimeters * 2),
            leaf.Height,
            precision: 6);
        Assert.Equal(14, leaf.Depth, precision: 6);
    }

    [Fact]
    public void Build_WithAnInteriorWallAndADoor_CreatesTheSegmentsTheLintelAndTheLeaf()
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
        Assert.Equal(Scene3DWallPlanner.wall_color, lintel.Color);

        // La hoja de la puerta sobresale de la pared y se distingue por su color.
        var leaf = boxes[3];
        Assert.Equal(145, leaf.CenterX, precision: 6);
        Assert.Equal(100, leaf.CenterY, precision: 6);
        Assert.Equal(91, leaf.Width, precision: 6);
        Assert.Equal(201, leaf.Height, precision: 6);
        Assert.Equal(14, leaf.Depth, precision: 6);
        Assert.Equal(Scene3DWallPlanner.door_color, leaf.Color);
    }

    [Fact]
    public void Build_WithAFullHeightDoorOnAnInteriorWall_DrawsTheLeafWithoutALintel()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250);
        var wall = CreateWall(0, 150, 400, 150, height: 250, doors: [CreateDoor(100, 90, 250)]);

        var boxes = Scene3DWallPlanner.Build(viewed, [wall]);

        Assert.Equal(3, boxes.Count);
        Assert.Equal(Scene3DWallPlanner.door_color, boxes[^1].Color);
    }

    [Fact]
    public void Build_WithARotatedRoom_RotatesTheWallsAndTheDoorLeaves()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250, rotation_y_degrees: 90);
        var wall = CreateWall(0, 0, 400, 0, thickness: 10, height: 250, doors: [CreateDoor(100, 90, 200)]);

        var boxes = Scene3DWallPlanner.Build(viewed, [wall]);

        var leaf = Assert.Single(boxes, box => box.Color == Scene3DWallPlanner.door_color);
        Assert.All(boxes, box => Assert.Equal(90, box.RotationYDegrees, precision: 6));
        Assert.Equal(90, leaf.RotationYDegrees, precision: 6);
        Assert.Equal(50, leaf.CenterX, precision: 6);
        Assert.Equal(205, leaf.CenterZ, precision: 6);
        Assert.Equal(Scene3DWallPlanner.door_color, leaf.Color);
    }

    [Fact]
    public void Build_WithInvalidSizes_UsesVisiblesMinimums()
    {
        var viewed = CreateLayoutItem(width: -10, depth: 0, height: 0);
        var wall = CreateWall(0, 0, 20, 0, thickness: 0, height: 0);

        var boxes = Scene3DWallPlanner.Build(viewed, [wall]);

        var box = Assert.Single(boxes);
        Assert.Equal(
            Scene3DWallPlanner.minimum_wall_height_centimeters
                + Scene3DWallPlanner.surface_overlap_centimeters,
            box.Height,
            precision: 6);
        Assert.Equal(
            (Scene3DWallPlanner.minimum_wall_height_centimeters
                - Scene3DWallPlanner.surface_overlap_centimeters) / 2,
            box.CenterY,
            precision: 6);
        Assert.Equal(0.5, box.Depth, precision: 6);
    }

    [Fact]
    public void BuildForScene_WithAChildRoom_OffsetsItsWallsAndDoors()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250);
        var child = CreateLayoutItem(
            parent_id: viewed.Id,
            name: "Cocina",
            absolute_x: 500,
            absolute_z: 0,
            width: 200,
            depth: 100,
            height: 250) with
        {
            Walls =
            [
                CreateWall(0, 0, 200, 0, thickness: 8, height: 250, doors: [CreateDoor(60, 80, 210)])
            ]
        };

        var boxes = Scene3DWallPlanner.BuildForScene([viewed, child], viewed.Id);

        // La hoja de la puerta queda desplazada a las coordenadas de la escena
        // junto con los tramos y el dintel de su pared.
        Assert.Equal(4, boxes.Count);
        var leaf = Assert.Single(boxes, box => box.Color == Scene3DWallPlanner.door_color);
        Assert.Equal(Scene3DWallPlanner.door_color, leaf.Color);
        Assert.Equal(600, leaf.CenterX, precision: 6);
        Assert.Equal(0, leaf.CenterZ, precision: 6);
        Assert.Equal(
            80 + (Scene3DWallPlanner.surface_overlap_centimeters * 2),
            leaf.Width,
            precision: 6);
        Assert.Equal(
            210 + (Scene3DWallPlanner.surface_overlap_centimeters * 2),
            leaf.Height,
            precision: 6);
    }

    [Fact]
    public void BuildForScene_WithTheViewedRoom_DrawsItsOwnWalls()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250) with
        {
            Walls = [CreateWall(0, 0, 400, 0, thickness: 8, height: 250, doors: [CreateDoor(100, 80, 210)])]
        };

        var boxes = Scene3DWallPlanner.BuildForScene([viewed], viewed.Id);

        Assert.Contains(boxes, box => box.Color == Scene3DWallPlanner.door_color);
    }

    [Fact]
    public void BuildForScene_WithoutWalls_ReturnsNothing()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250);

        var boxes = Scene3DWallPlanner.BuildForScene([viewed], viewed.Id);

        Assert.Empty(boxes);
    }

    [Fact]
    public void BuildForScene_IgnoresSpacesOutsideTheLevel()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250);
        var unrelated = CreateLayoutItem(
            name: "Otro",
            absolute_x: 2000,
            absolute_z: 2000,
            width: 200,
            depth: 100,
            height: 250) with
        {
            Walls = [CreateWall(0, 0, 200, 0)]
        };

        var boxes = Scene3DWallPlanner.BuildForScene([viewed, unrelated], viewed.Id);

        Assert.Empty(boxes);
    }

    [Fact]
    public void BuildForScene_WithoutTheViewedSpace_ReturnsNothing()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300, height: 250);

        var boxes = Scene3DWallPlanner.BuildForScene([viewed], Guid.NewGuid());

        Assert.Empty(boxes);
    }

    [Fact]
    public void BuildForScene_WithoutLayout_ReturnsNothing() =>
        Assert.Empty(Scene3DWallPlanner.BuildForScene([], Guid.NewGuid()));

    private static SpaceLayoutItemDto CreateLayoutItem(
        Guid? parent_id = null,
        string name = "Sala",
        double absolute_x = 0,
        double absolute_z = 0,
        decimal width = 300,
        decimal depth = 120,
        decimal height = 250,
        decimal rotation_y_degrees = 0) =>
        new(
            Guid.NewGuid(),
            parent_id,
            SpaceType.Room,
            name,
            "#4466AA",
            (decimal)absolute_x,
            0,
            (decimal)absolute_z,
            width,
            height,
            depth,
            rotation_y_degrees);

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

    private static SpaceDoorDto CreateDoor(decimal offset, decimal width, decimal height = 210) =>
        new(Guid.NewGuid(), offset, width, height);
}
