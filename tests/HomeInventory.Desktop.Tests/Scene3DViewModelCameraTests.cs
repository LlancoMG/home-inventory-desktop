using System.Windows.Media.Media3D;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DViewModelCameraTests
{
    [Fact]
    public void ViewModel_WithoutStoredWalls_HasNoWalls()
    {
        var root = CreateLayoutItem(width: 400, depth: 200, height: 250);

        var view_model = new Scene3DViewModel([root], root.Id);

        Assert.Empty(view_model.Walls);
    }

    [Fact]
    public void ViewModel_WithStoredWalls_ExposesTheWallsAndTheDoors()
    {
        var root = CreateLayoutItem(width: 400, depth: 200, height: 250) with
        {
            Walls =
            [
                new SpaceWallDto(
                    Guid.NewGuid(),
                    0,
                    100,
                    400,
                    100,
                    8,
                    250,
                    [new SpaceDoorDto(Guid.NewGuid(), 100, 80, 210)])
            ]
        };

        var view_model = new Scene3DViewModel([root], root.Id);

        Assert.Contains(
            view_model.Walls,
            wall => wall.Color == root.Color);
        Assert.Contains(view_model.Walls, wall => wall.Color == Scene3DWallPlanner.door_color);
    }

    [Fact]
    public void ViewModel_Overview_FramesTheWallsWithTheFloorAndFurniture()
    {
        var without_walls = CreateLayoutItem(width: 400, depth: 200, height: 250);
        var with_walls = without_walls with
        {
            Walls =
            [
                CreateWall(0, 0, 400, 0),
                CreateWall(400, 0, 400, 200),
                CreateWall(400, 200, 0, 200),
                CreateWall(0, 200, 0, 0)
            ]
        };

        var plain_view = new Scene3DViewModel([without_walls], without_walls.Id);
        var walled_view = new Scene3DViewModel([with_walls], with_walls.Id);
        var overview = walled_view.Camera;

        Assert.True(plain_view.Camera.Target.Y < 10);
        Assert.True(walled_view.Camera.Target.Y > 100);
        Assert.True(walled_view.Camera.Position.Y > overview.Target.Y);

        walled_view.ResetCamera();

        Assert.Equal(overview, walled_view.Camera);
    }

    [Fact]
    public void ViewModel_WithoutTheViewedSpace_HasNoWalls()
    {
        var root = CreateLayoutItem();

        var view_model = new Scene3DViewModel([root], Guid.NewGuid());

        Assert.Empty(view_model.Walls);
    }

    [Fact]
    public void ViewModel_MoveCamera_UpdatesTheCameraAndRaisesTheChange()
    {
        var root = CreateLayoutItem();
        var view_model = new Scene3DViewModel([root], root.Id);
        var before = view_model.Camera;
        var changed = 0;
        view_model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Scene3DViewModel.Camera))
            {
                changed++;
            }
        };

        view_model.MoveCamera(Scene3DMoveDirection.Forward, 30);

        Assert.NotEqual(before, view_model.Camera);
        Assert.Equal(1, changed);
        Assert.Equal(
            before.Target,
            view_model.Camera.Target - (view_model.Camera.Position - before.Position));
    }

    [Fact]
    public void ViewModel_SetCamera_CopiesTheView()
    {
        var root = CreateLayoutItem();
        var view_model = new Scene3DViewModel([root], root.Id);
        var view = new Scene3DCameraView(
            new Point3D(10, 80, 20),
            new Point3D(100, 40, 200),
            new Vector3D(0, 1, 0));

        view_model.SetCamera(view);

        Assert.Equal(view, view_model.Camera);
    }

    [Fact]
    public void ViewModel_MoveCamera_WithoutMovement_DoesNotRaiseTheChange()
    {
        var root = CreateLayoutItem();
        var view_model = new Scene3DViewModel([root], root.Id);
        var changed = 0;
        view_model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Scene3DViewModel.Camera))
            {
                changed++;
            }
        };

        view_model.MoveCamera(Scene3DMoveDirection.Forward, 0);

        Assert.Equal(0, changed);
    }

    private static SpaceWallDto CreateWall(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z) =>
        new(Guid.NewGuid(), start_x, start_z, end_x, end_z, 8, 250, []);

    private static SpaceLayoutItemDto CreateLayoutItem(
        decimal width = 300,
        decimal depth = 120,
        decimal height = 250) =>
        new(
            Guid.NewGuid(),
            null,
            SpaceType.Room,
            "Sala",
            "#4466AA",
            100,
            0,
            200,
            width,
            height,
            depth,
            0);
}
