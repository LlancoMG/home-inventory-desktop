using System.Windows.Input;
using System.Windows.Media.Media3D;
using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DCameraNavigatorTests
{
    [Fact]
    public void TryGetDirection_MapsTheNavigationKeys()
    {
        AssertDirection(Key.W, Scene3DMoveDirection.Forward);
        AssertDirection(Key.S, Scene3DMoveDirection.Backward);
        AssertDirection(Key.A, Scene3DMoveDirection.Left);
        AssertDirection(Key.D, Scene3DMoveDirection.Right);
        Assert.False(Scene3DCameraNavigator.TryGetDirection(Key.Q, out _));
        Assert.False(Scene3DCameraNavigator.TryGetDirection(Key.E, out _));
        Assert.False(Scene3DCameraNavigator.TryGetDirection(Key.F, out _));
    }

    [Fact]
    public void TryGetOrbit_MapQAndEToOppositeTurns()
    {
        Assert.True(Scene3DCameraNavigator.TryGetOrbit(Key.Q, out var left));
        Assert.True(Scene3DCameraNavigator.TryGetOrbit(Key.E, out var right));
        Assert.Equal(Scene3DCameraNavigator.orbit_step_degrees, left);
        Assert.Equal(-Scene3DCameraNavigator.orbit_step_degrees, right);
        Assert.False(Scene3DCameraNavigator.TryGetOrbit(Key.W, out _));
    }

    [Fact]
    public void Orbit_TurnsAroundTheTargetKeepingHeightAndDistance()
    {
        var view = CreateView(
            position: new Point3D(0, 100, -100),
            target: new Point3D(0, 100, 0));

        var orbited = Scene3DCameraNavigator.Orbit(
            view,
            Scene3DCameraNavigator.orbit_step_degrees);

        var radians = Scene3DCameraNavigator.orbit_step_degrees * Math.PI / 180.0;
        Assert.Equal(-100 * Math.Sin(radians), orbited.Position.X, precision: 6);
        Assert.Equal(100, orbited.Position.Y, precision: 6);
        Assert.Equal(-100 * Math.Cos(radians), orbited.Position.Z, precision: 6);
        Assert.Equal(view.Target, orbited.Target);
        Assert.Equal(view.UpDirection, orbited.UpDirection);
        Assert.Equal(
            (view.Position - view.Target).Length,
            (orbited.Position - orbited.Target).Length,
            precision: 6);
    }

    [Fact]
    public void Orbit_WithZeroDegrees_ReturnsTheSameView()
    {
        var view = CreateView(
            position: new Point3D(0, 100, -100),
            target: new Point3D(0, 100, 0));

        Assert.Same(view, Scene3DCameraNavigator.Orbit(view, 0));
    }

    [Fact]
    public void Move_Forward_AdvancesOnTheFloorAndKeepsTheHeight()
    {
        var view = CreateView(
            position: new Point3D(0, 100, 0),
            target: new Point3D(100, 100, 0));

        var moved = Scene3DCameraNavigator.Move(
            view,
            Scene3DMoveDirection.Forward,
            30);

        Assert.Equal(new Point3D(30, 100, 0), moved.Position);
        Assert.Equal(new Point3D(130, 100, 0), moved.Target);
        Assert.Equal(view.UpDirection, moved.UpDirection);
    }

    [Fact]
    public void Move_Right_UsesThePerpendicularOnTheFloor()
    {
        var view = CreateView(
            position: new Point3D(0, 100, 0),
            target: new Point3D(100, 100, 0));

        var moved = Scene3DCameraNavigator.Move(
            view,
            Scene3DMoveDirection.Right,
            30);

        Assert.Equal(new Point3D(0, 100, 30), moved.Position);
        Assert.Equal(new Point3D(100, 100, 30), moved.Target);
    }

    [Theory]
    [InlineData(Scene3DMoveDirection.Backward, -30, 0, 0)]
    [InlineData(Scene3DMoveDirection.Left, 0, 0, -30)]
    [InlineData(Scene3DMoveDirection.Up, 0, 30, 0)]
    [InlineData(Scene3DMoveDirection.Down, 0, -30, 0)]
    public void Move_UsesTheRequestedAxis(
        Scene3DMoveDirection direction,
        double delta_x,
        double delta_y,
        double delta_z)
    {
        var view = CreateView(
            position: new Point3D(0, 100, 0),
            target: new Point3D(100, 100, 0));
        var expected_delta = new Vector3D(delta_x, delta_y, delta_z);

        var moved = Scene3DCameraNavigator.Move(view, direction, 30);

        Assert.Equal(view.Position + expected_delta, moved.Position);
        Assert.Equal(view.Target + expected_delta, moved.Target);
    }

    [Fact]
    public void Move_Down_StopsAtTheFloor()
    {
        var view = CreateView(
            position: new Point3D(0, 20, 0),
            target: new Point3D(100, 20, 0));

        var moved = Scene3DCameraNavigator.Move(
            view,
            Scene3DMoveDirection.Down,
            30);

        Assert.Equal(
            Scene3DCameraNavigator.minimum_eye_height_centimeters,
            moved.Position.Y);
        Assert.Equal(
            Scene3DCameraNavigator.minimum_eye_height_centimeters,
            moved.Target.Y);
        Assert.Equal(0, moved.Position.X);
        Assert.Equal(0, moved.Position.Z);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Move_WithNonPositiveDistance_ReturnsTheSameView(double distance)
    {
        var view = CreateView(
            position: new Point3D(0, 100, 0),
            target: new Point3D(100, 100, 0));

        var moved = Scene3DCameraNavigator.Move(
            view,
            Scene3DMoveDirection.Forward,
            distance);

        Assert.Same(view, moved);
    }

    [Fact]
    public void Move_WithATopDownView_UsesTheDefaultForward()
    {
        var view = CreateView(
            position: new Point3D(0, 100, 0),
            target: new Point3D(0, 0, 0));

        var moved = Scene3DCameraNavigator.Move(
            view,
            Scene3DMoveDirection.Forward,
            30);

        Assert.Equal(new Point3D(0, 100, -30), moved.Position);
        Assert.Equal(new Point3D(0, 0, -30), moved.Target);
    }

    [Fact]
    public void Move_WithADiagonalView_NormalizesTheHorizontalDirection()
    {
        var view = CreateView(
            position: new Point3D(0, 100, 0),
            target: new Point3D(100, 100, 100));

        var moved = Scene3DCameraNavigator.Move(
            view,
            Scene3DMoveDirection.Forward,
            30);

        var expected = 30 / Math.Sqrt(2);
        Assert.Equal(expected, moved.Position.X, precision: 6);
        Assert.Equal(100, moved.Position.Y, precision: 6);
        Assert.Equal(expected, moved.Position.Z, precision: 6);
    }

    private static void AssertDirection(Key key, Scene3DMoveDirection expected)
    {
        Assert.True(Scene3DCameraNavigator.TryGetDirection(key, out var direction));
        Assert.Equal(expected, direction);
    }

    private static Scene3DCameraView CreateView(Point3D position, Point3D target) =>
        new(position, target, new Vector3D(0, 1, 0));
}
