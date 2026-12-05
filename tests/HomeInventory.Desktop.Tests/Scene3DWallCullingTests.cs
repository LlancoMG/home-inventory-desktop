using System.Windows.Media.Media3D;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DWallCullingTests
{
    [Fact]
    public void BuildDetailed_StoresTheOutwardNormalOfEachWall()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300);

        var detailed = Scene3DWallPlanner.BuildDetailed(viewed, CreateRoomWalls());

        Assert.Equal(4, detailed.Count);
        Assert.Contains(detailed, wall => IsWallAt(wall, 400, 150) && wall.OutwardX > 0.99);
        Assert.Contains(detailed, wall => IsWallAt(wall, 0, 150) && wall.OutwardX < -0.99);
        Assert.Contains(detailed, wall => IsWallAt(wall, 200, 300) && wall.OutwardZ > 0.99);
        Assert.Contains(detailed, wall => IsWallAt(wall, 200, 0) && wall.OutwardZ < -0.99);
    }

    [Fact]
    public void ShouldHide_WithTheCameraOnTheNearSide_HidesTheTwoNearWalls()
    {
        var detailed = Scene3DWallPlanner.BuildDetailed(
            CreateLayoutItem(width: 400, depth: 300),
            CreateRoomWalls());

        var hidden = detailed
            .Where(wall => Scene3DWallCulling.ShouldHide(wall, 1000, 1000))
            .ToList();

        Assert.Equal(2, hidden.Count);
        Assert.Contains(hidden, wall => wall.OutwardX > 0.99);
        Assert.Contains(hidden, wall => wall.OutwardZ > 0.99);
    }

    [Fact]
    public void ShouldHide_FromTheOppositeSide_HidesTheWallsThatWereVisible()
    {
        var detailed = Scene3DWallPlanner.BuildDetailed(
            CreateLayoutItem(width: 400, depth: 300),
            CreateRoomWalls());
        var hidden_before = detailed
            .Where(wall => Scene3DWallCulling.ShouldHide(wall, 1000, 1000))
            .ToHashSet();

        var hidden_after = detailed
            .Where(wall => Scene3DWallCulling.ShouldHide(wall, -1000, -1000))
            .ToHashSet();

        Assert.Equal(2, hidden_after.Count);
        Assert.Empty(hidden_before.Intersect(hidden_after));
    }

    [Fact]
    public void ShouldHide_WithTheCameraOverTheCenter_KeepsEveryWall()
    {
        var detailed = Scene3DWallPlanner.BuildDetailed(
            CreateLayoutItem(width: 400, depth: 300),
            CreateRoomWalls());

        Assert.All(
            detailed,
            wall => Assert.False(Scene3DWallCulling.ShouldHide(wall, 200, 150)));
    }

    [Fact]
    public void ShouldHide_OnABoundaryWallWithADoor_OnlyTheLeafExistsAndStaysVisible()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300);
        var wall = CreateWall(400, 0, 400, 300, doors: [CreateDoor(100, 80, 210)]);

        var detailed = Scene3DWallPlanner.BuildDetailed(viewed, [wall]);

        var door = Assert.Single(detailed);
        Assert.True(door.IsDoor);
        Assert.False(Scene3DWallCulling.ShouldHide(door, 1000, 150));
        Assert.False(Scene3DWallCulling.ShouldHide(door, 0, 150));
    }

    [Fact]
    public void ShouldHide_OnAnInteriorWallWithADoor_LintelAndSegmentsFollowTheWall()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300);
        var wall = CreateWall(0, 150, 400, 150, doors: [CreateDoor(100, 80, 210)]);

        var detailed = Scene3DWallPlanner.BuildDetailed(viewed, [wall]);

        Assert.Contains(detailed, item => item.IsDoor);
        var door = Assert.Single(detailed, item => item.IsDoor);
        Assert.False(Scene3DWallCulling.ShouldHide(door, 200, 1000));
        Assert.False(Scene3DWallCulling.ShouldHide(door, 200, 0));
        Assert.All(
            detailed.Where(item => !item.IsDoor),
            item => Assert.True(Scene3DWallCulling.ShouldHide(item, 200, 1000)));
        Assert.All(
            detailed.Where(item => !item.IsDoor),
            item => Assert.False(Scene3DWallCulling.ShouldHide(item, 200, 0)));
    }

    [Fact]
    public void IsFaceCoveredByDoor_MatchesTheDoorPlaneAndRejectsOtherWalls()
    {
        var face = new Scene3DFace(new GeometryModel3D(), 0, 1, 200, 0);
        var door = new Scene3DWallBox(
            new Scene3DBox(Guid.Empty, string.Empty, 200, 100, 0, 80, 200, 14, 0, "#C08A52"),
            Guid.NewGuid(),
            0,
            1,
            IsDoor: true);

        Assert.True(Scene3DWallCulling.IsFaceCoveredByDoor(face, door));
        Assert.False(Scene3DWallCulling.IsFaceCoveredByDoor(
            face,
            door with { Box = door.Box with { CenterZ = 20 } }));
        Assert.False(Scene3DWallCulling.IsFaceCoveredByDoor(
            face,
            door with { OutwardX = 1, OutwardZ = 0 }));
        Assert.False(Scene3DWallCulling.IsFaceCoveredByDoor(
            face,
            door with { IsDoor = false }));
    }

    [Fact]
    public void IsFaceCoveredByDoor_UsesWallOrientationWhenItsOutwardNormalIsUnknown()
    {
        var face = new Scene3DFace(new GeometryModel3D(), 0, 1, 200, 0);
        var door = new Scene3DWallBox(
            new Scene3DBox(Guid.Empty, string.Empty, 200, 100, 0, 80, 200, 14, 0, "#C08A52"),
            Guid.NewGuid(),
            0,
            0,
            IsDoor: true);

        Assert.True(Scene3DWallCulling.IsFaceCoveredByDoor(face, door));
    }

    [Fact]
    public void ShouldHide_WithARotatedRoom_UsesTheRotatedNormal()
    {
        var viewed = CreateLayoutItem(
            width: 400,
            depth: 300,
            rotation_y_degrees: 90);
        var wall = CreateWall(400, 0, 400, 300);

        var detailed = Assert.Single(Scene3DWallPlanner.BuildDetailed(viewed, [wall]));

        Assert.Equal(0, detailed.OutwardX, precision: 6);
        Assert.Equal(-1, detailed.OutwardZ, precision: 6);
        Assert.True(Scene3DWallCulling.ShouldHide(detailed, 200, -1000));
        Assert.False(Scene3DWallCulling.ShouldHide(detailed, 200, 1000));
    }

    [Fact]
    public void ShouldHide_WithoutAnOutwardNormal_UsesTheWallOrientation()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300);
        var wall = CreateWall(0, 150, 400, 150);

        var detailed = Assert.Single(Scene3DWallPlanner.BuildDetailed(viewed, [wall]));

        Assert.Equal(0, detailed.OutwardX, precision: 6);
        Assert.Equal(0, detailed.OutwardZ, precision: 6);
        Assert.True(Scene3DWallCulling.ShouldHide(detailed, 1000, 1000));
        Assert.False(Scene3DWallCulling.ShouldHide(detailed, 1000, -1000));
    }

    [Fact]
    public void ShouldHide_OnAnEllipseBoundary_UsesTheShapeNormal()
    {
        var viewed = CreateLayoutItem(
            width: 400,
            depth: 300,
            shape_kind: SpaceShapeKind.Ellipse);
        // Tramo tangente al lado derecho del óvalo, centrado en (400, 150).
        var wall = CreateWall(400, 140, 400, 160);

        var detailed = Assert.Single(Scene3DWallPlanner.BuildDetailed(viewed, [wall]));

        Assert.Equal(1, detailed.OutwardX, precision: 6);
        Assert.Equal(0, detailed.OutwardZ, precision: 6);
        Assert.True(Scene3DWallCulling.ShouldHide(detailed, 1000, 150));
        Assert.False(Scene3DWallCulling.ShouldHide(detailed, 0, 150));
        Assert.False(Scene3DWallCulling.ShouldHide(detailed, 200, 150));
    }

    [Fact]
    public void ShouldHide_OnAConcavePolygon_UsesTheActualOutside()
    {
        var viewed = CreateLayoutItem(
            width: 400,
            depth: 300,
            shape_kind: SpaceShapeKind.Polygon,
            shape_points: "0,0;1,0;1,0.6;0.4,0.6;0.4,1;0,1");
        // Borde vertical del hueco cóncavo: el interior queda a la izquierda y
        // el exterior a la derecha. El centro del rectángulo queda debajo del
        // hueco, así que una normal calculada desde el centro apuntaría al
        // interior en lugar de al exterior.
        var wall = CreateWall(160, 180, 160, 300);

        var detailed = Assert.Single(Scene3DWallPlanner.BuildDetailed(viewed, [wall]));

        Assert.Equal(1, detailed.OutwardX, precision: 6);
        Assert.Equal(0, detailed.OutwardZ, precision: 6);
        Assert.True(Scene3DWallCulling.ShouldHide(detailed, 1000, 240));
        Assert.False(Scene3DWallCulling.ShouldHide(detailed, 0, 240));
    }

    [Fact]
    public void BuildForSceneDetailed_OffsetsTheBoxAndKeepsTheNormal()
    {
        var viewed = CreateLayoutItem(width: 400, depth: 300);
        var child = CreateLayoutItem(
            parent_id: viewed.Id,
            name: "Cocina",
            absolute_x: 500,
            absolute_z: 0,
            width: 200,
            depth: 100) with
        {
            Walls = [CreateWall(200, 0, 200, 100)]
        };

        var detailed = Scene3DWallPlanner.BuildForSceneDetailed([viewed, child], viewed.Id);

        var wall = Assert.Single(detailed);
        Assert.Equal(700, wall.Box.CenterX, precision: 6);
        Assert.Equal(50, wall.Box.CenterZ, precision: 6);
        Assert.Equal(1, wall.OutwardX, precision: 6);
        Assert.Equal(0, wall.OutwardZ, precision: 6);
        Assert.Equal(child.Id, wall.SpaceId);
    }

    private static bool IsWallAt(Scene3DWallBox wall, double x, double z) =>
        Math.Abs(wall.Box.CenterX - x) < 0.01
        && Math.Abs(wall.Box.CenterZ - z) < 0.01;

    private static IReadOnlyList<SpaceWallDto> CreateRoomWalls() =>
    [
        CreateWall(0, 0, 400, 0),
        CreateWall(400, 0, 400, 300),
        CreateWall(400, 300, 0, 300),
        CreateWall(0, 300, 0, 0)
    ];

    private static SpaceLayoutItemDto CreateLayoutItem(
        Guid? parent_id = null,
        string name = "Sala",
        double absolute_x = 0,
        double absolute_z = 0,
        decimal width = 300,
        decimal depth = 120,
        decimal height = 250,
        decimal rotation_y_degrees = 0,
        SpaceShapeKind shape_kind = SpaceShapeKind.Rectangle,
        string shape_points = "") =>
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
            rotation_y_degrees,
            shape_kind,
            shape_points);

    private static SpaceWallDto CreateWall(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z,
        IReadOnlyList<SpaceDoorDto>? doors = null) =>
        new(
            Guid.NewGuid(),
            start_x,
            start_z,
            end_x,
            end_z,
            8,
            250,
            doors ?? []);

    private static SpaceDoorDto CreateDoor(
        decimal offset,
        decimal width,
        decimal height = 210) =>
        new(Guid.NewGuid(), offset, width, height);
}
