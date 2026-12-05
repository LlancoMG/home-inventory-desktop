using System.Windows.Media.Media3D;
using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DTransformCalculatorTests
{
    [Fact]
    public void TryIntersectRayPlane_ReturnsTheForwardIntersection()
    {
        var intersects = Scene3DTransformCalculator.TryIntersectRayPlane(
            new Point3D(2, 10, 4),
            new Vector3D(0, -1, 0),
            new Point3D(0, 0, 0),
            new Vector3D(0, 1, 0),
            out var intersection);

        Assert.True(intersects);
        Assert.Equal(new Point3D(2, 0, 4), intersection);
    }

    [Fact]
    public void TryIntersectRayPlane_RejectsParallelAndBackwardRays()
    {
        Assert.False(Scene3DTransformCalculator.TryIntersectRayPlane(
            new Point3D(0, 10, 0),
            new Vector3D(1, 0, 0),
            new Point3D(0, 0, 0),
            new Vector3D(0, 1, 0),
            out _));
        Assert.False(Scene3DTransformCalculator.TryIntersectRayPlane(
            new Point3D(0, 10, 0),
            new Vector3D(0, 1, 0),
            new Point3D(0, 0, 0),
            new Vector3D(0, 1, 0),
            out _));
    }

    [Fact]
    public void Resize_RotatesTheDragDeltaAndKeepsTheOppositeCornerFixed()
    {
        var box = CreateBox(rotation: 90);
        var handle = new Scene3DResizeHandle(1, 1, 1);
        var resized = Scene3DTransformCalculator.Resize(
            box,
            handle,
            new Vector3D(7, 5, -10));
        var fixed_before = Corner(box, -1, -1, -1);
        var fixed_after = Corner(resized, -1, -1, -1);

        Assert.Equal(110, resized.Width, precision: 6);
        Assert.Equal(85, resized.Height, precision: 6);
        Assert.Equal(67, resized.Depth, precision: 6);
        Assert.Equal(fixed_before, fixed_after);
    }

    [Fact]
    public void Resize_RespectsMinimumDimensions()
    {
        var box = CreateBox() with { Width = 20 };

        var resized = Scene3DTransformCalculator.Resize(
            box,
            new Scene3DResizeHandle(-1, -1, -1),
            new Vector3D(100, 100, 100));

        Assert.Equal(Scene3DTransformCalculator.minimum_dimension_centimeters, resized.Width);
        Assert.Equal(Scene3DTransformCalculator.minimum_dimension_centimeters, resized.Height);
        Assert.Equal(Scene3DTransformCalculator.minimum_dimension_centimeters, resized.Depth);
    }

    private static Point3D Corner(Scene3DBox box, int x_sign, int y_sign, int z_sign)
    {
        var radians = box.RotationYDegrees * Math.PI / 180;
        var local_x = x_sign * (box.Width / 2);
        var local_z = z_sign * (box.Depth / 2);
        return new Point3D(
            box.CenterX + (local_x * Math.Cos(radians)) + (local_z * Math.Sin(radians)),
            box.CenterY + (y_sign * box.Height / 2),
            box.CenterZ - (local_x * Math.Sin(radians)) + (local_z * Math.Cos(radians)));
    }

    private static Scene3DBox CreateBox(double rotation = 0) =>
        new(Guid.NewGuid(), "Mueble", 10, 20, 30, 100, 80, 60, rotation, "#4466AA");
}
