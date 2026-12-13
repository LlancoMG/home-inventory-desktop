using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DWallOpeningTests
{
    [Fact]
    public void Build_BoundaryOpening_ShowsWallSegmentsAndLintelWithoutDoorLeaf()
    {
        var viewed = new SpaceLayoutItemDto(
            Guid.NewGuid(),
            null,
            SpaceType.Room,
            "Sala",
            "#4466AA",
            0,
            0,
            0,
            400,
            250,
            300,
            0);
        var wall = new SpaceWallDto(
            Guid.NewGuid(),
            0,
            0,
            400,
            0,
            12,
            250,
            [new SpaceDoorDto(Guid.NewGuid(), 100, 120, 210, IsOpening: true)]);

        var boxes = Scene3DWallPlanner.Build(viewed, [wall]);

        Assert.Equal(3, boxes.Count);
        Assert.Equal(new double[] { 100, 180, 120 }, boxes.Select(box => box.Width));
        Assert.All(boxes, box => Assert.Equal(Scene3DWallPlanner.wall_color, box.Color));
        var lintel = Assert.Single(boxes, box => box.Height < 100);
        Assert.Equal(40.5, lintel.Height, precision: 6);
        Assert.Equal(229.75, lintel.CenterY, precision: 6);
    }

    [Fact]
    public void BuildForSceneDetailed_MirrorsAnOpeningToAnAdjacentRoom()
    {
        var home_id = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var first_room_id = Guid.Parse("20000000-0000-0000-0000-000000000001");
        var adjacent_room_id = Guid.Parse("30000000-0000-0000-0000-000000000001");
        var home = new SpaceLayoutItemDto(
            home_id,
            null,
            SpaceType.Home,
            "Casa",
            "#FFFFFF",
            0,
            0,
            0,
            2000,
            300,
            1500,
            0);
        var first_room = new SpaceLayoutItemDto(
            first_room_id,
            home_id,
            SpaceType.Room,
            "Sala",
            "#4466AA",
            0,
            0,
            0,
            400,
            250,
            300,
            0)
        {
            Walls =
            [
                new SpaceWallDto(
                    Guid.NewGuid(),
                    400,
                    0,
                    400,
                    300,
                    8,
                    250,
                    [new SpaceDoorDto(Guid.NewGuid(), 100, 80, 210, IsOpening: true)])
            ]
        };
        var adjacent_room = new SpaceLayoutItemDto(
            adjacent_room_id,
            home_id,
            SpaceType.Room,
            "Cocina",
            "#AA6644",
            400,
            0,
            0,
            400,
            250,
            300,
            0)
        {
            Walls =
            [
                new SpaceWallDto(Guid.NewGuid(), 0, 0, 0, 300, 8, 250, [])
            ]
        };

        var walls = Scene3DWallPlanner.BuildForSceneDetailed(
            [home, first_room, adjacent_room],
            home_id);

        var source_opening = Assert.Single(
            walls,
            wall => wall.SpaceId == first_room_id && wall.IsOpening);
        var mirrored_opening = Assert.Single(
            walls,
            wall => wall.SpaceId == adjacent_room_id && wall.IsOpening);
        Assert.Equal(source_opening.Box.CenterX, mirrored_opening.Box.CenterX, precision: 6);
        Assert.Equal(source_opening.Box.CenterZ, mirrored_opening.Box.CenterZ, precision: 6);
        Assert.Equal(source_opening.Box.Width, mirrored_opening.Box.Width, precision: 6);
    }

    [Fact]
    public void BuildForSceneDetailed_DoorOnASharedWall_OpensTheNeighborWallSoItShowsFromBothSides()
    {
        var home_id = Guid.NewGuid();
        var first_room_id = Guid.NewGuid();
        var adjacent_room_id = Guid.NewGuid();
        var home = new SpaceLayoutItemDto(home_id, null, SpaceType.Home, "Casa", "#FFFFFF", 0, 0, 0, 2000, 300, 1500, 0);
        var first_room = new SpaceLayoutItemDto(first_room_id, home_id, SpaceType.Room, "Sala", "#4466AA", 0, 0, 0, 400, 250, 300, 0)
        {
            Walls = [new SpaceWallDto(Guid.NewGuid(), 400, 0, 400, 300, 8, 250, [new SpaceDoorDto(Guid.NewGuid(), 100, 80, 210)])]
        };
        var adjacent_room = new SpaceLayoutItemDto(adjacent_room_id, home_id, SpaceType.Room, "Cocina", "#AA6644", 400, 0, 0, 400, 250, 300, 0)
        {
            Walls = [new SpaceWallDto(Guid.NewGuid(), 0, 0, 0, 300, 8, 250, [])]
        };

        var walls = Scene3DWallPlanner.BuildForSceneDetailed([home, first_room, adjacent_room], home_id);

        // La hoja sigue siendo una sola, la de la habitación que tiene la puerta.
        var leaf = Assert.Single(walls, wall => wall.IsDoor);
        Assert.Equal(first_room_id, leaf.SpaceId);

        // La pared vecina deja el hueco de la puerta: tramos a los lados, dintel y marca de abertura.
        var neighbor_hole = Assert.Single(walls, wall => wall.SpaceId == adjacent_room_id && wall.IsOpening);
        Assert.Equal(leaf.Box.CenterZ, neighbor_hole.Box.CenterZ, precision: 0);
        Assert.Equal(80, neighbor_hole.Box.Width, precision: 6);
        var neighbor_solid = walls.Where(wall => wall.SpaceId == adjacent_room_id && !wall.IsOpening && wall.Box.Height > 100).ToList();
        Assert.Equal(2, neighbor_solid.Count);
        Assert.Equal(220, neighbor_solid.Sum(wall => wall.Box.Width), precision: 6);
    }

    [Fact]
    public void BuildForSceneDetailed_UsesEachRoomsFillColorForItsWalls()
    {
        var home_id = Guid.NewGuid();
        var first_room_id = Guid.Parse("20000000-0000-0000-0000-000000000001");
        var second_room_id = Guid.Parse("30000000-0000-0000-0000-000000000001");
        var home = new SpaceLayoutItemDto(
            home_id,
            null,
            SpaceType.Home,
            "Casa",
            "#FFFFFF",
            0,
            0,
            0,
            2000,
            300,
            1500,
            0);
        var first_room = CreateRoomWithWalls(first_room_id, home_id, "Sala", 0) with
        {
            Color = "#4466AA"
        };
        var second_room = CreateRoomWithWalls(second_room_id, home_id, "Cocina", 500) with
        {
            Color = "#B04A70"
        };

        var walls = Scene3DWallPlanner.BuildForSceneDetailed(
            [home, first_room, second_room],
            home_id);

        var first_color = walls.First(wall => wall.SpaceId == first_room_id).Box.Color;
        var second_color = walls.First(wall => wall.SpaceId == second_room_id).Box.Color;
        Assert.Equal(first_room.Color, first_color);
        Assert.Equal(second_room.Color, second_color);
        Assert.NotEqual(first_color, second_color);
    }

    private static SpaceLayoutItemDto CreateRoomWithWalls(
        Guid id,
        Guid parent_id,
        string name,
        decimal position_x) =>
        new SpaceLayoutItemDto(
            id,
            parent_id,
            SpaceType.Room,
            name,
            "#4466AA",
            position_x,
            0,
            0,
            400,
            250,
            300,
            0)
        {
            Walls =
            [
                new SpaceWallDto(Guid.NewGuid(), 0, 0, 400, 0, 8, 250, [])
            ]
        };
}
