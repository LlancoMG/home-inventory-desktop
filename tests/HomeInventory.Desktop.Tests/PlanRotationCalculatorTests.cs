using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanRotationCalculatorTests
{
    [Fact]
    public void RotatePoint_NinetyDegreesAroundCenter()
    {
        var (x, z) = PlanRotationCalculator.RotatePoint(100, 100, 200, 200, 90);

        Assert.Equal(300, x);
        Assert.Equal(100, z);
    }

    [Fact]
    public void RotatePoint_ZeroDegrees_ReturnsSamePoint()
    {
        var (x, z) = PlanRotationCalculator.RotatePoint(10, 20, 100, 100, 0);

        Assert.Equal(10, x);
        Assert.Equal(20, z);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(360, 0)]
    [InlineData(-90, 270)]
    [InlineData(450, 90)]
    public void NormalizeAngle_ReturnsRangeZeroTo360(decimal input, decimal expected)
    {
        Assert.Equal(expected, PlanRotationCalculator.NormalizeAngle(input));
    }

    [Theory]
    [InlineData(350, 10, 20)]
    [InlineData(10, 350, -20)]
    [InlineData(0, 180, 180)]
    [InlineData(0, 270, -90)]
    public void ShortestDelta_ReturnsSignedShortestTurn(
        decimal from_degrees,
        decimal to_degrees,
        decimal expected)
    {
        Assert.Equal(expected, PlanRotationCalculator.ShortestDelta(from_degrees, to_degrees));
    }
}
