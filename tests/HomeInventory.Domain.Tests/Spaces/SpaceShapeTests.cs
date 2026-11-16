using HomeInventory.Domain.Spaces;

namespace HomeInventory.Domain.Tests.Spaces;

public sealed class SpaceShapeTests
{
    [Theory]
    [InlineData(SpaceShapeKind.Rectangle)]
    [InlineData(SpaceShapeKind.Ellipse)]
    public void TryNormalize_ShapesWithoutContour_ReturnsEmptyAndSucceeds(SpaceShapeKind kind)
    {
        var success = SpaceShape.TryNormalize(kind, "0,0;1,0;1,1", out var normalized, out var error);

        Assert.True(success);
        Assert.Equal(string.Empty, normalized);
        Assert.Null(error);
    }

    [Fact]
    public void TryNormalize_ValidPolygon_KeepsTheNormalizedPoints()
    {
        var success = SpaceShape.TryNormalize(
            SpaceShapeKind.Polygon,
            " 0.1,0.2 ; 0.5,0.8 ; 0.9,0.3 ",
            out var normalized,
            out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.Equal("0.1,0.2;0.5,0.8;0.9,0.3", normalized);
    }

    [Fact]
    public void TryNormalize_PolygonWithoutPoints_ReturnsFailure()
    {
        var success = SpaceShape.TryNormalize(SpaceShapeKind.Polygon, "  ", out _, out var error);

        Assert.False(success);
        Assert.Contains("tres puntos", error);
    }

    [Fact]
    public void TryNormalize_PolygonWithInvalidToken_ReturnsFailure()
    {
        var success = SpaceShape.TryNormalize(
            SpaceShapeKind.Polygon,
            "0,0;1,1;fin,2",
            out _,
            out var error);

        Assert.False(success);
        Assert.Contains("x,y", error);
    }

    [Theory]
    [InlineData("0,0;1,0;1.2,1")]
    [InlineData("0,0;1,-0.1;1,1")]
    public void TryNormalize_PolygonOutsideTheUnitSquare_ReturnsFailure(string points)
    {
        var success = SpaceShape.TryNormalize(SpaceShapeKind.Polygon, points, out _, out var error);

        Assert.False(success);
        Assert.Contains("entre 0 y 1", error);
    }

    [Fact]
    public void TryNormalize_PolygonWithTooFewPoints_ReturnsFailure()
    {
        var success = SpaceShape.TryNormalize(SpaceShapeKind.Polygon, "0,0;1,1", out _, out var error);

        Assert.False(success);
        Assert.Contains("tres puntos", error);
    }

    [Fact]
    public void TryNormalize_PolygonWithTooManyPoints_ReturnsFailure()
    {
        var points = string.Join(
            ';',
            Enumerable.Range(0, SpaceShape.maximum_points + 1)
                .Select(index => $"0.{index % 10},0.5"));

        var success = SpaceShape.TryNormalize(SpaceShapeKind.Polygon, points, out _, out var error);

        Assert.False(success);
        Assert.Contains(SpaceShape.maximum_points.ToString(), error);
    }

    [Fact]
    public void Parse_ReturnsOnlyWellFormedPoints()
    {
        var points = SpaceShape.Parse("0,0; roto ;0.5,0.5;0.9,1");

        Assert.Equal(3, points.Count);
        Assert.Equal((0m, 0m), points[0]);
        Assert.Equal((0.5m, 0.5m), points[1]);
        Assert.Equal((0.9m, 1m), points[2]);
    }

    [Fact]
    public void Parse_EmptyContour_ReturnsNoPoints()
    {
        Assert.Empty(SpaceShape.Parse(null));
        Assert.Empty(SpaceShape.Parse(string.Empty));
    }
}
