using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanTransformCalculatorTests
{
    [Fact]
    public void CalculateResize_MovesTheDraggedCornerAndKeepsTheOppositeOne()
    {
        var result = PlanTransformCalculator.CalculateResize(
            position_x: 100,
            position_z: 100,
            width: 100,
            depth: 80,
            rotation_y_degrees: 0,
            handle: "SE",
            delta_x_pixels: 34,
            delta_z_pixels: 17,
            scale: 0.4,
            grid_step_centimeters: 10);

        // 34 px / 0.4 = 85 cm y 17 px / 0.4 = 42,5 cm desde la esquina arrastrada.
        Assert.Equal(190m, result.Width);
        Assert.Equal(120m, result.Depth);
        Assert.Equal(100m, result.PositionX);
        Assert.Equal(100m, result.PositionZ);
    }

    [Fact]
    public void CalculateResize_GrowsTowardsTheTopLeftWithTheNorthWestHandle()
    {
        var result = PlanTransformCalculator.CalculateResize(
            position_x: 100,
            position_z: 100,
            width: 100,
            depth: 80,
            rotation_y_degrees: 0,
            handle: "NW",
            delta_x_pixels: -34,
            delta_z_pixels: -17,
            scale: 0.4,
            grid_step_centimeters: 10);

        Assert.Equal(190m, result.Width);
        Assert.Equal(120m, result.Depth);
        Assert.Equal(10m, result.PositionX);
        Assert.Equal(60m, result.PositionZ);
    }

    [Fact]
    public void CalculateResize_KeepsTheLayoutWhenThePointerDoesNotMove()
    {
        var result = PlanTransformCalculator.CalculateResize(
            position_x: 100,
            position_z: 100,
            width: 100,
            depth: 80,
            rotation_y_degrees: 90,
            handle: "SE",
            delta_x_pixels: 0,
            delta_z_pixels: 0,
            scale: 0.4,
            grid_step_centimeters: 10);

        Assert.Equal(100m, result.Width);
        Assert.Equal(80m, result.Depth);
        Assert.Equal(100m, result.PositionX);
        Assert.Equal(100m, result.PositionZ);
    }

    [Fact]
    public void CalculateResize_UsesTheRotatedAxesOfTheSpace()
    {
        // Con 90° el ancho local crece hacia abajo en el lienzo.
        var result = PlanTransformCalculator.CalculateResize(
            position_x: 100,
            position_z: 100,
            width: 100,
            depth: 80,
            rotation_y_degrees: 90,
            handle: "SE",
            delta_x_pixels: 0,
            delta_z_pixels: 16,
            scale: 0.4,
            grid_step_centimeters: 10);

        Assert.Equal(140m, result.Width);
        Assert.Equal(80m, result.Depth);
        Assert.Equal(80m, result.PositionX);
        Assert.Equal(120m, result.PositionZ);
    }

    [Fact]
    public void CalculateResize_StopsAtTheMinimumSizeAndKeepsTheAnchor()
    {
        var result = PlanTransformCalculator.CalculateResize(
            position_x: 100,
            position_z: 100,
            width: 100,
            depth: 80,
            rotation_y_degrees: 0,
            handle: "SE",
            delta_x_pixels: -98,
            delta_z_pixels: -78,
            scale: 1,
            grid_step_centimeters: 10);

        Assert.Equal(PlanTransformCalculator.minimum_size_centimeters, result.Width);
        Assert.Equal(PlanTransformCalculator.minimum_size_centimeters, result.Depth);
        Assert.Equal(100m, result.PositionX);
        Assert.Equal(100m, result.PositionZ);
    }

    [Fact]
    public void CalculateResize_AllowsTheRectangleToGrowPastTheAnchor()
    {
        var result = PlanTransformCalculator.CalculateResize(
            position_x: 100,
            position_z: 100,
            width: 100,
            depth: 80,
            rotation_y_degrees: 0,
            handle: "SE",
            delta_x_pixels: -400,
            delta_z_pixels: 0,
            scale: 1,
            grid_step_centimeters: 10);

        Assert.Equal(300m, result.Width);
        Assert.Equal(80m, result.Depth);
        Assert.Equal(-200m, result.PositionX);
        Assert.Equal(100m, result.PositionZ);
    }

    [Fact]
    public void CalculateResize_WithAltKeepsOneDecimalWithoutSnapping()
    {
        var result = PlanTransformCalculator.CalculateResize(
            position_x: 100,
            position_z: 100,
            width: 100,
            depth: 80,
            rotation_y_degrees: 0,
            handle: "SE",
            delta_x_pixels: 13.74,
            delta_z_pixels: 6.2,
            scale: 1,
            grid_step_centimeters: 10,
            snap_to_grid: false);

        Assert.Equal(113.7m, result.Width);
        Assert.Equal(86.2m, result.Depth);
        Assert.Equal(100m, result.PositionX);
        Assert.Equal(100m, result.PositionZ);
    }

    [Theory]
    [InlineData("N")]
    [InlineData("Rotate")]
    [InlineData("")]
    public void CalculateResize_RejectsHandlesThatAreNotCorners(string handle)
    {
        Assert.Throws<ArgumentException>(() => PlanTransformCalculator.CalculateResize(
            0,
            0,
            100,
            80,
            0,
            handle,
            10,
            10,
            1,
            10));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void CalculateResize_RejectsAZeroOrNegativeScale(double scale)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanTransformCalculator.CalculateResize(
            0,
            0,
            100,
            80,
            0,
            "SE",
            10,
            10,
            scale,
            10));
    }

    [Theory]
    [InlineData(0, 0, 90, 90)]
    [InlineData(0, 0, 44, 45)]
    [InlineData(0, 0, -44, 315)]
    [InlineData(0, 170, -170, 15)]
    [InlineData(180, 0, 90, 270)]
    [InlineData(355, 0, 90, 90)]
    public void CalculateRotation_SnapsToFifteenDegreesAndWrapsAround(
        double start_rotation_degrees,
        double start_angle_degrees,
        double current_angle_degrees,
        double expected_degrees)
    {
        var rotation = PlanTransformCalculator.CalculateRotation(
            (decimal)start_rotation_degrees,
            start_angle_degrees,
            current_angle_degrees);

        Assert.Equal((decimal)expected_degrees, rotation);
    }

    [Fact]
    public void CalculateRotation_KeepsThePreviousRotationWhenThePointerStarts()
    {
        var rotation = PlanTransformCalculator.CalculateRotation(45, 120, 120);

        Assert.Equal(45m, rotation);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-15)]
    public void CalculateRotation_RejectsAZeroOrNegativeStep(double step_degrees)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlanTransformCalculator.CalculateRotation(0, 0, 90, step_degrees));
    }

    [Theory]
    [InlineData(10, 0, 0)]
    [InlineData(0, 10, 90)]
    [InlineData(-10, 0, 180)]
    [InlineData(0, -10, -90)]
    public void AngleDegrees_ReturnsTheAngleFromTheCenterInScreenCoordinates(
        double point_x,
        double point_z,
        double expected_degrees)
    {
        var angle = PlanTransformCalculator.AngleDegrees(0, 0, point_x, point_z);

        Assert.Equal(expected_degrees, angle, 6);
    }
}
