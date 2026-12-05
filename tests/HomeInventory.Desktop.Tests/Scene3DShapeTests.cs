using System.Windows.Media.Media3D;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DShapeTests
{
    [Fact]
    public void BuildVisual_EllipseFloorUsesAnEllipticalPrism()
    {
        var space = CreateSpace(SpaceShapeKind.Ellipse);
        var floor = Scene3DSceneBuilder.CreateFloor(space);

        var visual = Scene3DVisualBuilder.BuildVisual(floor);
        var mesh = Assert.IsType<MeshGeometry3D>(visual.Model.Geometry);

        Assert.True(mesh.Positions.Count > 24);
        Assert.Contains(mesh.Positions, point => Math.Abs(point.X - 400) < 0.001
            && Math.Abs(point.Z - 150) < 0.001);
        Assert.DoesNotContain(mesh.Positions, point => Math.Abs(point.X) < 0.001
            && Math.Abs(point.Z) < 0.001);
    }

    [Fact]
    public void BuildVisual_ConcavePolygonRoomUsesItsEdgesAndTriangulatesItsFloor()
    {
        const string shape_points = "0,0;0.5,0;1,0;1,0.6;0.4,0.6;0.4,1;0,1";
        var space = CreateSpace(SpaceShapeKind.Polygon, shape_points);
        var box = Scene3DSceneBuilder.ToBox(space, space, opacity: 1, is_open_container: true);

        var visual = Scene3DVisualBuilder.BuildVisual(box);
        var floor_mesh = Assert.IsType<MeshGeometry3D>(visual.Models[^1].Geometry);

        Assert.Equal(7, visual.Faces.Count);
        Assert.Equal(12, floor_mesh.Positions.Count);
        Assert.DoesNotContain(
            visual.Models.SelectMany(model => ((MeshGeometry3D)model.Geometry).Positions),
            point => Math.Abs(point.X - 399.9) < 0.001
                && Math.Abs(point.Z - 299.9) < 0.001);
    }

    [Fact]
    public void BuildForScene_UsesTheSpaceColorForItsWallGroup()
    {
        var space = CreateSpace(SpaceShapeKind.Rectangle, color: "#18B7A0") with
        {
            Walls = [new SpaceWallDto(Guid.NewGuid(), 50, 50, 250, 50, 8, 250, [])]
        };

        var wall = Assert.Single(Scene3DWallPlanner.BuildForScene([space], space.Id));

        Assert.Equal(space.Color, wall.Color);
    }

    private static SpaceLayoutItemDto CreateSpace(
        SpaceShapeKind shape_kind,
        string shape_points = "",
        string color = "#4466AA")
    {
        var id = Guid.NewGuid();
        return new SpaceLayoutItemDto(
            id,
            null,
            SpaceType.Room,
            "Sala",
            color,
            0,
            0,
            0,
            400,
            250,
            300,
            0,
            shape_kind,
            shape_points);
    }
}
