using System.Threading;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Desktop.Views;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DViewNavigationTests
{
    [Fact]
    public void Scene3DView_DisablesMouseCameraMotionAndHidesTheAxesAndViewCube()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var view = new Scene3DView();
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));

                Assert.Equal(MouseAction.None, viewport.RotateGesture.MouseAction);
                Assert.Equal(MouseAction.None, viewport.PanGesture.MouseAction);
                Assert.False(viewport.ShowCoordinateSystem);
                Assert.False(viewport.ShowViewCube);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_HidesTheHelpTextOnTheFirstInteraction()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var view = new Scene3DView();
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));

                Assert.True(view.IsHelpTextVisible);

                viewport.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120)
                {
                    RoutedEvent = System.Windows.UIElement.PreviewMouseWheelEvent
                });

                Assert.False(view.IsHelpTextVisible);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_ReloadingTheSameLevelPreservesTheCamera()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem();
                var view = new Scene3DView();
                view.Load([root], root.Id);
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                camera.Position = new Point3D(80, 120, 240);
                camera.LookDirection = new Vector3D(10, -20, -40);
                var expected_position = camera.Position;
                var expected_target = camera.Position + camera.LookDirection;

                view.Load([root with { Name = "Casa actualizada" }], root.Id);

                camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                Assert.Equal(expected_position, camera.Position);
                Assert.Equal(expected_target, camera.Position + camera.LookDirection);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_SelectSpace_DoesNotMoveTheCameraOrTheBoxes()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var room = CreateLayoutItem();
                var furniture = CreateLayoutItem() with
                {
                    Id = Guid.NewGuid(),
                    ParentId = room.Id,
                    Type = SpaceType.Furniture,
                    Name = "Alacena",
                    AbsoluteX = 120,
                    AbsoluteZ = 40,
                    Width = 100,
                    Depth = 60
                };
                var view = new Scene3DView();
                view.Load([room, furniture], room.Id);
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                var before_camera = view_model.Camera;
                var before_box = Assert.Single(view_model.Boxes, box => box.Id == furniture.Id);

                view.SelectSpace(furniture.Id);

                Assert.Equal(before_camera, view_model.Camera);
                Assert.Equal(before_box, view_model.SelectedBox);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_Load_BuildsTheStoredWallsAsAGroup()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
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
                var view = new Scene3DView();
                view.Load([root], root.Id);

                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var wall_group = Assert.Single(
                    viewport.Children
                        .OfType<ModelVisual3D>()
                        .Select(visual => visual.Content)
                        .OfType<Model3DGroup>(),
                    group => group.Children.OfType<GeometryModel3D>().Count() == 6);

                Assert.Equal(6, wall_group.Children.Count);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_MoveCamera_UpdatesTheViewportAndTheModel()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem();
                var view = new Scene3DView();
                view.Load([root], root.Id);
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                var before = view_model.Camera;

                view.MoveCamera(Scene3DMoveDirection.Forward);

                var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                Assert.NotEqual(before, view_model.Camera);
                Assert.Equal(view_model.Camera.Position, camera.Position);
                Assert.Equal(
                    view_model.Camera.Target,
                    camera.Position + camera.LookDirection);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_MoveCamera_Fast_UsesTheMultipliedStep()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem();
                var view = new Scene3DView();
                view.Load([root], root.Id);
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                var before = view_model.Camera;

                view.MoveCamera(Scene3DMoveDirection.Forward, fast: true);

                var moved = (view_model.Camera.Position - before.Position).Length;
                Assert.Equal(
                    Scene3DCameraNavigator.step_centimeters
                        * Scene3DCameraNavigator.fast_step_multiplier,
                    moved,
                    precision: 6);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_LoadWithoutTheViewedSpace_HasNoSceneOrWalls()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem();
                var view = new Scene3DView();
                view.Load([root], Guid.NewGuid());

                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                Assert.DoesNotContain(
                    viewport.Children.OfType<ModelVisual3D>(),
                    visual => visual.Content is GeometryModel3D);
                Assert.DoesNotContain(
                    viewport.Children
                        .OfType<ModelVisual3D>()
                        .Select(visual => visual.Content)
                        .OfType<Model3DGroup>(),
                    group => group.Children.OfType<GeometryModel3D>().Any());
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_MoveCamera_WithoutAPerspectiveCamera_RebuildsIt()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem();
                var view = new Scene3DView();
                view.Load([root], root.Id);
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                viewport.Camera = new OrthographicCamera();

                view.MoveCamera(Scene3DMoveDirection.Forward);

                Assert.IsType<PerspectiveCamera>(viewport.Camera);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_MoveCamera_WithAZeroLookDirection_KeepsWorking()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem();
                var view = new Scene3DView();
                view.Load([root], root.Id);
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                camera.LookDirection = new Vector3D(0, 0, 0);

                view.MoveCamera(Scene3DMoveDirection.Forward);

                var rebuilt = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                Assert.True(rebuilt.LookDirection.LengthSquared > 0);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_TryMoveWithKey_HandlesNavigationKeysAndModifiers()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var view = new Scene3DView();
                Assert.False(view.TryMoveWithKey(Key.W, ModifierKeys.None));
                view.MoveCamera(Scene3DMoveDirection.Forward);

                var root = CreateLayoutItem();
                view.Load([root], root.Id);
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                var before = view_model.Camera;

                // Mantener la tecla no mueve por sí solo: el temporizador
                // aplica el paso continuo cuando corresponde.
                Assert.True(view.TryMoveWithKey(Key.W, ModifierKeys.None));
                Assert.Equal(before, view_model.Camera);
                view.AdvanceCamera(0.05, fast: false);
                Assert.NotEqual(before, view_model.Camera);
                Assert.True(view.ReleaseKey(Key.W));
                Assert.False(view.ReleaseKey(Key.W));

                var after_move = view_model.Camera;
                Assert.False(view.TryMoveWithKey(Key.W, ModifierKeys.Control));
                Assert.False(view.TryMoveWithKey(Key.F, ModifierKeys.None));
                Assert.Equal(after_move, view_model.Camera);

                Assert.True(view.TryMoveWithKey(Key.Q, ModifierKeys.Shift));
                view.AdvanceCamera(0.05, fast: true);
                Assert.NotEqual(after_move, view_model.Camera);
                Assert.True(view.ReleaseKey(Key.Q));

                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                Assert.Equal(view_model.Camera.Position, camera.Position);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_OrbitCamera_UpdatesTheViewportCamera()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem();
                var view = new Scene3DView();
                view.Load([root], root.Id);
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                var before = Assert.IsType<PerspectiveCamera>(viewport.Camera).Position;

                view_model.OrbitCamera(Scene3DCameraNavigator.orbit_step_degrees);

                var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                Assert.NotEqual(before, camera.Position);
                Assert.Equal(view_model.Camera.Position, camera.Position);
                Assert.Equal(
                    view_model.Camera.Target,
                    camera.Position + camera.LookDirection);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_OrbitFromTheCurrentCamera_PreservesZoomAndFieldOfView()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var view = new Scene3DView();
                var root = CreateLayoutItem();
                view.Load([root], root.Id);
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                camera.Position = new Point3D(10, 120, -100);
                camera.LookDirection = new Vector3D(30, -20, 80);
                camera.FieldOfView = 42;
                var initial_distance = camera.LookDirection.Length;

                Assert.True(view.TryMoveWithKey(Key.Q, ModifierKeys.None));
                view.AdvanceCamera(0.05, fast: false);
                Assert.True(view.ReleaseKey(Key.Q));
                view.AdvanceCamera(0.05, fast: false);
                view.ResetCameraMotion();

                camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                Assert.Equal(initial_distance, camera.LookDirection.Length, precision: 6);
                Assert.Equal(42, camera.FieldOfView);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_AdvanceCamera_MovesInFourDirections()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem();
                var view = new Scene3DView();
                view.Load([root], root.Id);
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                var baseline = view_model.Camera;

                var forward = MoveOnce(view, view_model, baseline, Key.W);
                var backward = MoveOnce(view, view_model, baseline, Key.S);
                var right = MoveOnce(view, view_model, baseline, Key.D);
                var left = MoveOnce(view, view_model, baseline, Key.A);

                Assert.True(forward.Length > 0);
                Assert.True(right.Length > 0);
                Assert.Equal(-forward.X, backward.X, precision: 4);
                Assert.Equal(-forward.Y, backward.Y, precision: 4);
                Assert.Equal(-forward.Z, backward.Z, precision: 4);
                Assert.Equal(-right.X, left.X, precision: 4);
                Assert.Equal(-right.Y, left.Y, precision: 4);
                Assert.Equal(-right.Z, left.Z, precision: 4);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_HidesTheNearWallsAndUpdatesThemWhenTheCameraMoves()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateRoomWithWalls();
                var view = new Scene3DView();
                view.Load([root], root.Id);
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var wall_group = Assert.Single(
                    viewport.Children
                        .OfType<ModelVisual3D>()
                        .Select(visual => visual.Content)
                        .OfType<Model3DGroup>(),
                    group => group.Children.OfType<GeometryModel3D>().Count() == 8);

                var hidden_at_start = HiddenModels(wall_group);
                Assert.Equal(2, hidden_at_start.Count);
                Assert.Equal(
                    2,
                    wall_group.Children.OfType<GeometryModel3D>().Count(model => IsCutaway(model) && model.Material is not null));

                var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                camera.Position = new Point3D(-2000, 500, -2000);
                camera.LookDirection = new Point3D(200, 0, 150) - camera.Position;

                var hidden_after_orbit = HiddenModels(wall_group);
                Assert.Equal(2, hidden_after_orbit.Count);
                Assert.Empty(hidden_at_start.Intersect(hidden_after_orbit));

                camera.Position = new Point3D(200, 2000, 150);
                camera.LookDirection = new Vector3D(0, -1, 0);

                Assert.Empty(HiddenModels(wall_group));
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    private static HashSet<GeometryModel3D> HiddenModels(Model3DGroup group) =>
        group.Children
            .OfType<GeometryModel3D>()
            .Where(model => model.Material is null)
            .Where(model => !IsCutaway(model))
            .ToHashSet();

    /// <summary>Zócalo de una pared recortada: es el único modelo bajo del grupo.</summary>
    private static bool IsCutaway(GeometryModel3D model) =>
        model.Bounds.SizeY <= Scene3DWallCulling.cutaway_height_centimeters + 1;

    private static SpaceLayoutItemDto CreateRoomWithWalls()
    {
        var root = CreateLayoutItem(width: 400, depth: 300, height: 250);
        return root with
        {
            Walls =
            [
                CreateWall(0, 0, 400, 0),
                CreateWall(400, 0, 400, 300),
                CreateWall(400, 300, 0, 300),
                CreateWall(0, 300, 0, 0)
            ]
        };
    }

    private static SpaceWallDto CreateWall(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z) =>
        new(Guid.NewGuid(), start_x, start_z, end_x, end_z, 8, 250, []);

    private static Vector3D MoveOnce(
        Scene3DView view,
        Scene3DViewModel view_model,
        Scene3DCameraView baseline,
        Key key)
    {
        view_model.SetCamera(baseline);
        Assert.True(view.TryMoveWithKey(key, ModifierKeys.None));
        view.AdvanceCamera(0.05, fast: false);
        Assert.True(view.ReleaseKey(key));
        view.ResetCameraMotion();

        return view_model.Camera.Position - baseline.Position;
    }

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
