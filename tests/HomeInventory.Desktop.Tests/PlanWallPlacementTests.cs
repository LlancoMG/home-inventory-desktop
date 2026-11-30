using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanWallPlacementTests
{
    [Fact]
    public void ResolvePoint_WithoutWalls_ConvertsToCentimeters()
    {
        var point = PlanWallPlacementCalculator.ResolvePoint(
            pointer_x_pixels: 200,
            pointer_y_pixels: 150,
            walls: [],
            scale: 0.5,
            origin_x: 100,
            origin_y: 50);

        Assert.Equal(200m, point.X);
        Assert.Equal(200m, point.Z);
        Assert.Equal(200, point.PixelX, precision: 6);
        Assert.Equal(150, point.PixelY, precision: 6);
        Assert.False(point.IsSnapped);
        Assert.False(point.IsEndpoint);
    }

    [Fact]
    public void ResolvePoint_NearAnEndpoint_PrefersTheEndpointOverTheWallBody()
    {
        var wall = CreateWall(0, 0, 400, 0);

        // El punto está a 2,8 cm del extremo y a 2 cm del cuerpo: gana el extremo.
        var point = PlanWallPlacementCalculator.ResolvePoint(
            pointer_x_pixels: 211,
            pointer_y_pixels: 11,
            walls: [wall],
            scale: 0.5,
            origin_x: 10,
            origin_y: 10);

        Assert.Equal(400m, point.X);
        Assert.Equal(0m, point.Z);
        Assert.True(point.IsSnapped);
        Assert.True(point.IsEndpoint);
    }

    [Fact]
    public void ResolvePoint_NearTheWallBody_ProjectsOntoTheWall()
    {
        var wall = CreateWall(0, 0, 400, 0);

        var point = PlanWallPlacementCalculator.ResolvePoint(
            pointer_x_pixels: 110,
            pointer_y_pixels: 17.5,
            walls: [wall],
            scale: 0.5,
            origin_x: 10,
            origin_y: 10);

        Assert.Equal(200m, point.X);
        Assert.Equal(0m, point.Z);
        Assert.True(point.IsSnapped);
        Assert.False(point.IsEndpoint);
    }

    [Fact]
    public void ResolvePoint_FarFromEveryWall_KeepsThePointer()
    {
        var wall = CreateWall(0, 0, 400, 0);

        var point = PlanWallPlacementCalculator.ResolvePoint(
            pointer_x_pixels: 110,
            pointer_y_pixels: 210,
            walls: [wall],
            scale: 0.5,
            origin_x: 10,
            origin_y: 10);

        Assert.Equal(200m, point.X);
        Assert.Equal(400m, point.Z);
        Assert.False(point.IsSnapped);
    }

    [Fact]
    public void CalculateDraft_ReportsLengthAngleAndPreview()
    {
        var start = CreatePoint(0, 0);
        var end = CreatePoint(300, 0);

        var draft = PlanWallPlacementCalculator.CalculateDraft(
            start,
            end,
            scale: 0.5,
            origin_x: 10,
            origin_y: 10);

        Assert.True(draft.IsValid);
        Assert.Equal(300m, draft.Length);
        Assert.Equal(0, draft.AngleDegrees, precision: 6);
        Assert.Equal("300 cm", draft.LengthLabel);
        Assert.Equal("0°", draft.AngleLabel);
        Assert.Equal(10, draft.Preview.X1, precision: 6);
        Assert.Equal(160, draft.Preview.X2, precision: 6);
        Assert.Equal(4, draft.Preview.Thickness, precision: 6);
        Assert.Contains("Haz clic para crearla", draft.Hint);
    }

    [Theory]
    [InlineData(0, 0, 0, 100, 270)]
    [InlineData(0, 0, 0, -100, 90)]
    [InlineData(0, 0, 200, 0, 0)]
    [InlineData(0, 0, -200, 0, 180)]
    public void CalculateDraft_MeasuresTheAngleCounterclockwiseFromTheRight(
        double start_x,
        double start_z,
        double end_x,
        double end_z,
        double expected_angle)
    {
        var draft = PlanWallPlacementCalculator.CalculateDraft(
            CreatePoint(start_x, start_z),
            CreatePoint(end_x, end_z),
            scale: 0.5,
            origin_x: 10,
            origin_y: 10);

        Assert.Equal(expected_angle, draft.AngleDegrees, precision: 6);
    }

    [Fact]
    public void CalculateDraft_TooShort_IsInvalid()
    {
        var draft = PlanWallPlacementCalculator.CalculateDraft(
            CreatePoint(0, 0),
            CreatePoint(5, 0),
            scale: 0.5,
            origin_x: 10,
            origin_y: 10);

        Assert.False(draft.IsValid);
        Assert.Contains("al menos 10 cm", draft.Hint);
        Assert.False(draft.Preview.IsValid);
    }

    [Fact]
    public void CalculateDraft_JoinedToAWall_SaysItIsUnited()
    {
        var start = PlanWallPlacementCalculator.ResolvePoint(
            pointer_x_pixels: 10,
            pointer_y_pixels: 10,
            walls: [CreateWall(0, 0, 400, 0)],
            scale: 0.5,
            origin_x: 10,
            origin_y: 10);

        var draft = PlanWallPlacementCalculator.CalculateDraft(
            start,
            CreatePoint(200, 200),
            scale: 0.5,
            origin_x: 10,
            origin_y: 10);

        Assert.True(draft.IsValid);
        Assert.Contains("Unida a una pared existente", draft.Hint);
    }

    private static PlanWallPoint CreatePoint(double x, double z)
    {
        var (pixel_x, pixel_y) = PlanWallPlacementCalculator.ToPixels(
            (decimal)x,
            (decimal)z,
            scale: 0.5,
            origin_x: 10,
            origin_y: 10);
        return new PlanWallPoint(
            (decimal)x,
            (decimal)z,
            pixel_x,
            pixel_y,
            IsSnapped: false,
            IsEndpoint: false);
    }

    private static SpaceWallDto CreateWall(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z) =>
        new(Guid.NewGuid(), start_x, start_z, end_x, end_z, 8, 250, []);
}
