using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanSnapCalculatorTests
{
    [Theory]
    [InlineData(122, 50, 100)]
    [InlineData(128, 50, 150)]
    [InlineData(125, 50, 150)]
    [InlineData(20, 25, 25)]
    [InlineData(12, 25, 0)]
    public void SnapPosition_RoundsToTheNearestGridLine(
        double value_centimeters,
        double grid_step_centimeters,
        double expected_centimeters)
    {
        Assert.Equal(
            (decimal)expected_centimeters,
            PlanSnapCalculator.SnapPosition(value_centimeters, grid_step_centimeters));
    }

    [Theory]
    [InlineData(-30, 50)]
    [InlineData(-1, 50)]
    public void SnapPosition_NeverReturnsNegativeCoordinates(double value_centimeters, double grid_step_centimeters)
    {
        Assert.Equal(0m, PlanSnapCalculator.SnapPosition(value_centimeters, grid_step_centimeters));
    }

    [Fact]
    public void SnapPosition_WithoutAGridRoundsToOneDecimal()
    {
        Assert.Equal(12.3m, PlanSnapCalculator.SnapPosition(12.34, 0));
        Assert.Equal(0m, PlanSnapCalculator.SnapPosition(-2.5, 0));
    }

    [Fact]
    public void CalculateMove_ConvertsPixelsToCentimetersAndSnaps()
    {
        var (x, z) = PlanSnapCalculator.CalculateMove(
            origin_x_centimeters: 100,
            origin_z_centimeters: 100,
            delta_x_pixels: 40,
            delta_z_pixels: -40,
            scale: 0.4,
            grid_step_centimeters: 50);

        Assert.Equal(200m, x);
        Assert.Equal(0m, z);
    }

    [Fact]
    public void CalculateMove_WithAltMovesFreelyWithinOneDecimal()
    {
        var (x, z) = PlanSnapCalculator.CalculateMove(
            origin_x_centimeters: 100,
            origin_z_centimeters: 100,
            delta_x_pixels: 13.74,
            delta_z_pixels: -6.2,
            scale: 1,
            grid_step_centimeters: 50,
            snap_to_grid: false);

        Assert.Equal(113.7m, x);
        Assert.Equal(93.8m, z);
    }

    [Fact]
    public void CalculateMove_ClampsFreeMovementAtTheOrigin()
    {
        var (x, z) = PlanSnapCalculator.CalculateMove(
            origin_x_centimeters: 10,
            origin_z_centimeters: 20,
            delta_x_pixels: -400,
            delta_z_pixels: -400,
            scale: 1,
            grid_step_centimeters: 50,
            snap_to_grid: false);

        Assert.Equal(0m, x);
        Assert.Equal(0m, z);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.4)]
    public void CalculateMove_RejectsAZeroOrNegativeScale(double scale)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanSnapCalculator.CalculateMove(
            0,
            0,
            10,
            10,
            scale,
            50));
    }

    [Fact]
    public void SnapToNeighbors_JoinsTheRightEdgeOfTheMovingSpace()
    {
        var neighbors = new[] { new PlanNeighborRect(100, 0, 50, 50) };

        var (x, z) = PlanSnapCalculator.SnapToNeighbors(152, 0, 40, 40, neighbors);

        Assert.Equal(150m, x);
        Assert.Equal(0m, z);
    }

    [Fact]
    public void SnapToNeighbors_JoinsTheBottomEdgeOfTheMovingSpace()
    {
        var neighbors = new[] { new PlanNeighborRect(0, 0, 100, 50) };

        var (x, z) = PlanSnapCalculator.SnapToNeighbors(0, 54, 100, 40, neighbors);

        Assert.Equal(0m, x);
        Assert.Equal(50m, z);
    }

    [Fact]
    public void SnapToNeighbors_AlignsTheStartOfBothSpaces()
    {
        var neighbors = new[] { new PlanNeighborRect(100, 0, 50, 50) };

        var (x, _) = PlanSnapCalculator.SnapToNeighbors(98, 0, 40, 40, neighbors);

        Assert.Equal(100m, x);
    }

    [Fact]
    public void SnapToNeighbors_IgnoresNeighborsBeyondTheThreshold()
    {
        var neighbors = new[] { new PlanNeighborRect(100, 0, 50, 50) };

        var (x, z) = PlanSnapCalculator.SnapToNeighbors(400, 300, 40, 40, neighbors);

        Assert.Equal(400m, x);
        Assert.Equal(300m, z);
    }

    [Fact]
    public void SnapToNeighbors_WithoutNeighborsKeepsThePosition()
    {
        var (x, z) = PlanSnapCalculator.SnapToNeighbors(123.4m, 56.7m, 40, 40, []);

        Assert.Equal(123.4m, x);
        Assert.Equal(56.7m, z);
    }

    [Fact]
    public void SnapToNeighbors_NeverReturnsNegativeCoordinates()
    {
        var neighbors = new[] { new PlanNeighborRect(0, 0, 100, 100) };

        var (x, z) = PlanSnapCalculator.SnapToNeighbors(-6, -6, 40, 40, neighbors);

        Assert.Equal(0m, x);
        Assert.Equal(0m, z);
    }

    [Fact]
    public void SnapToNeighbors_WithAZeroThresholdKeepsThePosition()
    {
        var neighbors = new[] { new PlanNeighborRect(100, 0, 50, 50) };

        var (x, z) = PlanSnapCalculator.SnapToNeighbors(
            152,
            4,
            40,
            40,
            neighbors,
            threshold_centimeters: 0);

        Assert.Equal(152m, x);
        Assert.Equal(4m, z);
    }
}
