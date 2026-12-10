using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Pruebas del plano 2D: imanes de la herramienta Paredes, margen de paneo y
/// selección de sub espacios en dos clics.
/// </summary>
public sealed class PlanEditingTests
{
    private const double scale = 1;
    private const double origin = 0;
    private const double grid_step = 50;

    [Theory]
    [InlineData(10, 1)]
    [InlineData(50, 5)]
    [InlineData(500, 10)]
    public void LengthStepFor_IsATenthOfTheGridBetweenOneAndTenCentimeters(double grid, double expected) =>
        Assert.Equal(expected, PlanWallSnapCalculator.LengthStepFor(grid));

    [Theory]
    [InlineData(100, 4, 1, 0)]
    [InlineData(-100, 6, -1, 0)]
    [InlineData(3, 100, 0, 1)]
    [InlineData(-2, -100, 0, -1)]
    public void SnapDirection_KeepsNearlyStraightLinesExactlyOnTheAxis(
        double delta_x,
        double delta_z,
        double expected_x,
        double expected_z)
    {
        var (x, z) = PlanWallSnapCalculator.SnapDirection(delta_x, delta_z);

        Assert.Equal(expected_x, x);
        Assert.Equal(expected_z, z);
    }

    [Fact]
    public void SnapDirection_UsesFifteenDegreeSteps()
    {
        var (x, z) = PlanWallSnapCalculator.SnapDirection(100, 80);

        Assert.Equal(Math.Cos(45 * Math.PI / 180), x, precision: 9);
        Assert.Equal(Math.Sin(45 * Math.PI / 180), z, precision: 9);
    }

    [Fact]
    public void ResolveStart_RoundsAFreePointToTheLengthStep()
    {
        var point = PlanWallSnapCalculator.ResolveStart(103, 98, [], scale, origin, origin, grid_step);

        Assert.Equal(105m, point.X);
        Assert.Equal(100m, point.Z);
        Assert.False(point.IsSnapped);
    }

    [Fact]
    public void ResolveStart_WithoutMagnetism_FollowsThePointer()
    {
        var point = PlanWallSnapCalculator.ResolveStart(
            103,
            98,
            [],
            scale,
            origin,
            origin,
            grid_step,
            use_magnetism: false);

        Assert.Equal(103m, point.X);
        Assert.Equal(98m, point.Z);
    }

    [Fact]
    public void ResolveEnd_StraightensAWobblyHorizontalWallAndRoundsItsLength()
    {
        var start = Point(0, 0);

        var end = PlanWallSnapCalculator.ResolveEnd(start, 203, 11, [], scale, origin, origin, grid_step);

        Assert.Equal(205m, end.X);
        Assert.Equal(0m, end.Z);
        Assert.False(end.IsSnapped);
    }

    [Fact]
    public void ResolveEnd_NearAnExistingEndpoint_JoinsIt()
    {
        var walls = new[] { Wall(300, -100, 300, 100) };

        var end = PlanWallSnapCalculator.ResolveEnd(Point(0, 0), 296, 97, walls, scale, origin, origin, grid_step);

        Assert.Equal(300m, end.X);
        Assert.Equal(100m, end.Z);
        Assert.True(end.IsEndpoint);
    }

    [Fact]
    public void ResolveEnd_StopsWhereTheWallCrossesAnother()
    {
        var walls = new[] { Wall(300, -400, 300, 400) };

        var end = PlanWallSnapCalculator.ResolveEnd(Point(0, 0), 312, 40, walls, scale, origin, origin, grid_step);

        Assert.Equal(300m, end.X);
        Assert.Equal(0m, end.Z);
        Assert.True(end.IsSnapped);
    }

    [Fact]
    public void ResolveEnd_AlignsWithTheCornerOfAnotherWall()
    {
        // La esquina libre (250, 200) está lejos para unirse, pero una pared
        // horizontal que pasa por debajo termina alineada con ella.
        var walls = new[] { Wall(250, 200, 250, 600) };

        var end = PlanWallSnapCalculator.ResolveEnd(Point(0, 0), 243, 2, walls, scale, origin, origin, grid_step);

        Assert.Equal(250m, end.X);
        Assert.Equal(0m, end.Z);
        Assert.False(end.IsSnapped);
    }

    [Fact]
    public void ResolveEnd_IgnoresTheJointsOfACurvedWall()
    {
        // Tramos casi alineados: sus uniones no son esquinas ni imanes.
        var walls = new[]
        {
            Wall(250, 100, 252, 200),
            Wall(252, 200, 250, 300)
        };

        // Sin filtrar, la unión (x = 252) sería el imán más cercano; se usa la
        // esquina libre (x = 250).
        var end = PlanWallSnapCalculator.ResolveEnd(Point(0, 0), 253, 1, walls, scale, origin, origin, grid_step);

        Assert.Equal(250m, end.X);
        Assert.Equal(0m, end.Z);
    }

    [Fact]
    public void ResolveEnd_AlongAnExistingWall_IsJoinedToIt()
    {
        var walls = new[] { Wall(0, 0, 400, 0) };

        var end = PlanWallSnapCalculator.ResolveEnd(Point(400, 0), 200, 2, walls, scale, origin, origin, grid_step);

        Assert.Equal(200m, end.X);
        Assert.Equal(0m, end.Z);
        Assert.True(end.IsSnapped);
    }

    [Fact]
    public void ResolveEnd_WithoutMagnetismOrOnTheStart_ReturnsTheRawPoint()
    {
        var free = PlanWallSnapCalculator.ResolveEnd(
            Point(0, 0),
            203,
            11,
            [],
            scale,
            origin,
            origin,
            grid_step,
            use_magnetism: false);
        var same = PlanWallSnapCalculator.ResolveEnd(Point(50, 50), 50, 50, [], scale, origin, origin, grid_step);

        Assert.Equal(203m, free.X);
        Assert.Equal(11m, free.Z);
        Assert.Equal(50m, same.X);
        Assert.Equal(50m, same.Z);
    }

    [Theory]
    [InlineData(800, 400)]
    [InlineData(602, 301)]
    [InlineData(0, 0)]
    public void CalculatePanMargin_IsHalfTheViewport(double viewport, double expected) =>
        Assert.Equal(expected, PlanViewportCalculator.CalculatePanMargin(viewport));

    [Theory]
    [InlineData(2000, 800, 600)]
    [InlineData(500, 800, 0)]
    public void CalculateCenteredOffset_CentersTheContent(double extent, double viewport, double expected) =>
        Assert.Equal(expected, PlanViewportCalculator.CalculateCenteredOffset(extent, viewport));

    [Fact]
    public async Task SubSpaces_OnlyAcceptClicksAfterTheirFurnitureIsSelected()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var shelf_id = await context.CreateShelfAsync(furniture_id, "Estante");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);

        var furniture = Assert.Single(view_model.PlanSpaces, space => space.Id == furniture_id);
        var shelf = Assert.Single(view_model.PlanSpaces, space => space.Id == shelf_id);
        Assert.True(furniture.IsPickable);
        Assert.False(shelf.IsPickable);

        view_model.SelectPlanSpace(furniture);
        Assert.True(shelf.IsPickable);

        view_model.SelectPlanSpace(shelf);
        Assert.True(shelf.IsPickable);

        view_model.SelectPlanSpace(null);
        Assert.False(shelf.IsPickable);
        Assert.True(furniture.IsPickable);
    }

    private static PlanWallPoint Point(decimal x, decimal z) =>
        new(x, z, (double)x, (double)z, IsSnapped: false, IsEndpoint: false);

    private static SpaceWallDto Wall(decimal start_x, decimal start_z, decimal end_x, decimal end_z) =>
        new(Guid.NewGuid(), start_x, start_z, end_x, end_z, 8, 250, []);
}
