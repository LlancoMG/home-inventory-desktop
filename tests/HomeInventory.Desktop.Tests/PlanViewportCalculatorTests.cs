using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Pruebas de los cálculos de zoom, paneo y rotación del plano 2D. La lógica
/// vive fuera de la ventana para poder validar el comportamiento sin WPF.
/// </summary>
public sealed class PlanViewportCalculatorTests
{
    [Theory]
    [InlineData(PlanPanDirection.Left, -80, 0)]
    [InlineData(PlanPanDirection.Right, 80, 0)]
    [InlineData(PlanPanDirection.Up, 0, -80)]
    [InlineData(PlanPanDirection.Down, 0, 80)]
    public void CalculatePanDelta_MovesInTheRequestedDirection(
        PlanPanDirection direction,
        double expected_horizontal,
        double expected_vertical)
    {
        var (horizontal, vertical) = PlanViewportCalculator.CalculatePanDelta(direction);

        Assert.Equal(expected_horizontal, horizontal, 3);
        Assert.Equal(expected_vertical, vertical, 3);
    }

    [Fact]
    public void CalculatePanDelta_FastMultipliesTheStep()
    {
        var (horizontal, vertical) = PlanViewportCalculator.CalculatePanDelta(
            PlanPanDirection.Right,
            fast: true);

        Assert.Equal(PlanViewportCalculator.fast_pan_step_pixels, horizontal, 3);
        Assert.Equal(0, vertical, 3);
    }

    [Fact]
    public void CalculatePanDelta_UnknownDirection_DoesNotMove()
    {
        var (horizontal, vertical) = PlanViewportCalculator.CalculatePanDelta(
            (PlanPanDirection)99);

        Assert.Equal((0.0, 0.0), (horizontal, vertical));
    }

    [Theory]
    [InlineData(7, 0, false)]
    [InlineData(0, -7, false)]
    [InlineData(8, 0, true)]
    [InlineData(0, -8, true)]
    public void ShouldStartSpaceDrag_RequiresAnIntentionalPointerMovement(
        double delta_x,
        double delta_y,
        bool expected)
    {
        Assert.Equal(expected, PlanViewportCalculator.ShouldStartSpaceDrag(delta_x, delta_y));
    }

    [Fact]
    public void CalculateFitZoom_ShrinksLargeContentAndLeavesAMargin()
    {
        var zoom = PlanViewportCalculator.CalculateFitZoom(1000, 500, 500, 400);

        Assert.Equal(500 / (1000 * PlanViewportCalculator.fit_margin_factor), zoom, 6);
        Assert.InRange(zoom, PlanViewportCalculator.minimum_zoom, 1.0);
    }

    [Fact]
    public void CalculateFitZoom_NeverZoomsInBeyondOneHundredPercent()
    {
        var zoom = PlanViewportCalculator.CalculateFitZoom(200, 120, 1600, 900);

        Assert.Equal(1.0, zoom, 6);
    }

    [Fact]
    public void CalculateFitZoom_RespectsTheMinimumAndInvalidSizes()
    {
        var tiny = PlanViewportCalculator.CalculateFitZoom(100000, 100000, 100, 100);

        Assert.Equal(PlanViewportCalculator.minimum_zoom, tiny, 6);
        Assert.Equal(1.0, PlanViewportCalculator.CalculateFitZoom(0, 100, 100, 100), 6);
        Assert.Equal(1.0, PlanViewportCalculator.CalculateFitZoom(100, 100, 0, 0), 6);
    }

    [Fact]
    public void ClampOffsets_KeepsTheViewportInsideTheContent()
    {
        var negative = PlanViewportCalculator.ClampOffsets(-40, -10, 800, 600, 400, 300);
        var beyond = PlanViewportCalculator.ClampOffsets(900, 700, 800, 600, 400, 300);
        var inside = PlanViewportCalculator.ClampOffsets(150, 120, 800, 600, 400, 300);

        Assert.Equal((0.0, 0.0), negative);
        Assert.Equal((400.0, 300.0), beyond);
        Assert.Equal((150.0, 120.0), inside);
    }

    [Fact]
    public void ClampOffsets_SmallContentHasNoOffset()
    {
        var offsets = PlanViewportCalculator.ClampOffsets(80, 60, 500, 300, 800, 600);

        Assert.Equal((0.0, 0.0), offsets);
    }

    [Fact]
    public void CalculateRotatedBounds_ReturnsTheAxisAlignedBounds()
    {
        var rectangle = new PlanPixelRect(0, 0, 100, 50, 90);
        var bounds = PlanLayoutCalculator.CalculateRotatedBounds(rectangle);

        Assert.Equal(50, bounds.Width, 3);
        Assert.Equal(100, bounds.Height, 3);
        Assert.Equal(25, bounds.Left, 3);
        Assert.Equal(-25, bounds.Top, 3);
    }

    [Fact]
    public void CalculateRotatedBounds_WithoutRotationReturnsTheSameRectangle()
    {
        var rectangle = new PlanPixelRect(10, 20, 100, 50);

        Assert.Equal(rectangle, PlanLayoutCalculator.CalculateRotatedBounds(rectangle));
    }

    [Fact]
    public void CalculateRotationPadding_AccountsForTheLargestRotation()
    {
        var rectangles = new[]
        {
            new PlanPixelRect(0, 0, 100, 100, 45),
            new PlanPixelRect(0, 0, 200, 40, 0),
        };

        var (padding_x, padding_y) = PlanLayoutCalculator.CalculateRotationPadding(rectangles);

        var rotated_size = 100 * Math.Sqrt(2);
        Assert.Equal((rotated_size - 100) / 2, padding_x, 3);
        Assert.Equal((rotated_size - 100) / 2, padding_y, 3);
        Assert.Equal((0.0, 0.0), PlanLayoutCalculator.CalculateRotationPadding([]));
    }

    [Fact]
    public void CalculateCanvasSize_IncludesTheRotatedFigure()
    {
        var rectangle = new PlanPixelRect(100, 100, 100, 100, 45);
        var bounds = PlanLayoutCalculator.CalculateRotatedBounds(rectangle);

        var canvas = PlanLayoutCalculator.CalculateCanvasSize([rectangle], 50, 60);

        Assert.Equal(bounds.Left + bounds.Width + PlanLayoutCalculator.margin, canvas.Width, 3);
        Assert.Equal(bounds.Top + bounds.Height + PlanLayoutCalculator.margin, canvas.Height, 3);
    }

    [Fact]
    public void CalculateCanvasSize_UsesTheOriginAsMinimum()
    {
        var canvas = PlanLayoutCalculator.CalculateCanvasSize([], 70, 90);

        Assert.Equal(70 + PlanLayoutCalculator.margin, canvas.Width, 3);
        Assert.Equal(90 + PlanLayoutCalculator.margin, canvas.Height, 3);
    }

    [Fact]
    public void ToCentimeters_SubtractsTheOriginAndNeverReturnsNegative()
    {
        var value = PlanLayoutCalculator.ToCentimeters(124, 0.4, 24);
        var outside = PlanLayoutCalculator.ToCentimeters(10, 0.4, 24);

        Assert.Equal(250, value, 3);
        Assert.Equal(0, outside, 3);
        Assert.Equal(0, PlanLayoutCalculator.ToCentimeters(100, 0), 3);
    }

    [Fact]
    public void CalculateZoomedOffsets_KeepsTheAnchorWithDifferentOrigins()
    {
        var (horizontal, vertical) = PlanLayoutCalculator.CalculateZoomedOffsets(
            100,
            50,
            200,
            150,
            1.0,
            2.0,
            previous_origin_x: 24,
            previous_origin_y: 24,
            new_origin_x: 50,
            new_origin_y: 40);

        // El punto bajo el cursor queda en el mismo lugar aunque el origen crezca.
        var canvas_x = 100 + 200;
        var expected = 50 + ((canvas_x - 24) * 2.0);
        Assert.Equal(100 + (expected - canvas_x), horizontal, 3);

        var canvas_y = 50 + 150;
        var expected_y = 40 + ((canvas_y - 24) * 2.0);
        Assert.Equal(50 + (expected_y - canvas_y), vertical, 3);
    }

    [Fact]
    public void PlanSpaceViewModel_RespectsTheCanvasOrigin()
    {
        var plan_space = new PlanSpaceViewModel(new PlanSpaceGeometry(
            Guid.NewGuid(),
            "Cocina",
            HomeInventory.Domain.Spaces.SpaceType.Room,
            "#224488",
            100,
            50,
            400,
            300,
            0,
            1));

        plan_space.ApplyScale(0.4, 60, 70);

        Assert.Equal(60 + (100 * 0.4), plan_space.Left, 3);
        Assert.Equal(70 + (50 * 0.4), plan_space.Top, 3);
        Assert.Equal(160, plan_space.Width, 3);
        Assert.Equal(120, plan_space.Height, 3);
    }

    [Theory]
    [InlineData(PlanToolKind.Rectangle, SpaceShapeKind.Rectangle)]
    [InlineData(PlanToolKind.Ellipse, SpaceShapeKind.Ellipse)]
    [InlineData(PlanToolKind.Polygon, SpaceShapeKind.Polygon)]
    public void TryGetShapeKind_ReturnsTheShapeOfTheTool(
        PlanToolKind tool,
        SpaceShapeKind expected_shape)
    {
        Assert.True(tool.TryGetShapeKind(out var shape_kind));
        Assert.Equal(expected_shape, shape_kind);
    }

    [Fact]
    public void TryGetShapeKind_SelectToolDoesNotCreate()
    {
        Assert.False(PlanToolKind.Select.TryGetShapeKind(out _));
    }
}
