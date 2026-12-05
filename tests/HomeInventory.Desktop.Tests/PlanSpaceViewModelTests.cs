using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanSpaceViewModelTests
{
    [Fact]
    public void ApplyScale_ShowsDetailsWhenThereIsRoomForThem()
    {
        var plan_space = CreatePlanSpace("#FFFFFF", width: 400, depth: 400);

        plan_space.ApplyScale(0.4);

        Assert.Equal(24, plan_space.Left, 3);
        Assert.Equal(24, plan_space.Top, 3);
        Assert.Equal(160, plan_space.Width, 3);
        Assert.Equal(160, plan_space.Height, 3);
        Assert.True(plan_space.ShowDetails);
        Assert.Equal("400 × 400 cm", plan_space.SizeLabel);
        Assert.Equal(PlanSpaceColor.dark_text, plan_space.ForegroundColor);
        Assert.Contains("Cocina", plan_space.ToolTipText);
        Assert.Contains("Habitación", plan_space.ToolTipText);
        Assert.Contains("Arrastra para mover", plan_space.ToolTipText);
        Assert.Equal("Cocina, Habitación, 400 × 400 cm", plan_space.AccessibleName);
    }

    [Fact]
    public void ApplyScale_HidesDetailsWhenTheSpaceBecomesSmall()
    {
        var plan_space = CreatePlanSpace("#224488", width: 40, depth: 30);

        plan_space.ApplyScale(0.4);

        Assert.False(plan_space.ShowDetails);
        Assert.Equal(PlanSpaceColor.light_text, plan_space.ForegroundColor);

        plan_space.ApplyScale(3.0);

        Assert.True(plan_space.ShowDetails);
        Assert.Equal("40 × 30 cm", plan_space.SizeLabel);
    }

    [Fact]
    public void ApplyScale_RejectsAZeroOrNegativeScale()
    {
        var plan_space = CreatePlanSpace("#224488", width: 40, depth: 30);

        Assert.Throws<ArgumentOutOfRangeException>(() => plan_space.ApplyScale(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => plan_space.ApplyScale(-1));
    }

    [Fact]
    public void BoundaryColor_IsWhiteForRooms()
    {
        var first = new PlanSpaceViewModel(new PlanSpaceGeometry(
            Guid.Parse("20000000-0000-0000-0000-000000000001"),
            "Sala",
            SpaceType.Room,
            "#4466AA",
            0,
            0,
            400,
            300,
            0,
            1));
        var second = new PlanSpaceViewModel(new PlanSpaceGeometry(
            Guid.Parse("30000000-0000-0000-0000-000000000001"),
            "Cocina",
            SpaceType.Room,
            "#4466AA",
            0,
            0,
            400,
            300,
            0,
            1));

        Assert.Equal("#FFFFFF", first.BoundaryColor);
        Assert.Equal("#FFFFFF", second.BoundaryColor);
    }

    [Fact]
    public void WallLines_UseTheSpaceFillColor()
    {
        var plan_space = new PlanSpaceViewModel(new PlanSpaceGeometry(
            Guid.NewGuid(),
            "Sala",
            SpaceType.Room,
            "#18B7A0",
            0,
            0,
            400,
            300,
            0,
            1)
        {
            Walls = [new SpaceWallDto(Guid.NewGuid(), 50, 50, 250, 50, 8, 250, [])]
        });

        plan_space.ApplyScale(1);

        Assert.Single(plan_space.WallLines);
        Assert.Equal(plan_space.Color, plan_space.WallLines[0].Color);
    }

    [Fact]
    public void MoveToCentimeters_UpdatesThePositionAndTheRectangle()
    {
        var plan_space = CreatePlanSpace("#224488", width: 100, depth: 80);
        plan_space.ApplyScale(0.4);

        plan_space.MoveToCentimeters(150, 200);

        Assert.Equal(150m, plan_space.PositionX);
        Assert.Equal(200m, plan_space.PositionZ);
        Assert.Equal(24 + (150 * 0.4), plan_space.Left, 3);
        Assert.Equal(24 + (200 * 0.4), plan_space.Top, 3);
        Assert.True(plan_space.HasUncommittedMovement);

        plan_space.MoveToCentimeters(-20, -30);

        Assert.Equal(0m, plan_space.PositionX);
        Assert.Equal(0m, plan_space.PositionZ);
    }

    [Fact]
    public void MarkPositionCommitted_KeepsTheNewPositionAndClearsTheChangeFlag()
    {
        var plan_space = CreatePlanSpace("#224488", width: 100, depth: 80);
        plan_space.ApplyScale(0.4);
        plan_space.MoveToCentimeters(150, 200);

        plan_space.MarkPositionCommitted();

        Assert.False(plan_space.HasUncommittedMovement);
        Assert.Equal(150m, plan_space.PositionX);

        plan_space.MoveToCentimeters(300, 200);
        plan_space.RevertPosition();

        Assert.Equal(150m, plan_space.PositionX);
        Assert.Equal(200m, plan_space.PositionZ);
        Assert.False(plan_space.HasUncommittedMovement);
    }

    [Fact]
    public void ApplyVersion_UpdatesTheOptimisticConcurrencyVersion()
    {
        var plan_space = CreatePlanSpace("#224488", width: 100, depth: 80);

        plan_space.ApplyVersion(7);

        Assert.Equal(7, plan_space.Version);
    }

    [Fact]
    public void ApplyResize_UpdatesTheSizeThePositionAndTheLabels()
    {
        var plan_space = CreatePlanSpace("#224488", width: 100, depth: 80);
        plan_space.ApplyScale(0.4);

        plan_space.ApplyResize(60, 40, 200, 150);

        Assert.Equal(200m, plan_space.WidthCentimeters);
        Assert.Equal(150m, plan_space.DepthCentimeters);
        Assert.Equal(48, plan_space.Left, 3);
        Assert.Equal(40, plan_space.Top, 3);
        Assert.Equal(80, plan_space.Width, 3);
        Assert.Equal(60, plan_space.Height, 3);
        Assert.Equal("200 × 150 cm", plan_space.SizeLabel);
        Assert.True(plan_space.HasUncommittedLayout);
    }

    [Fact]
    public void ApplyRotation_NormalizesTheAngleAndRaisesTheTransform()
    {
        var plan_space = CreatePlanSpace("#224488", width: 100, depth: 80);
        plan_space.ApplyScale(0.4);

        plan_space.ApplyRotation(45);

        Assert.Equal(45m, plan_space.RotationYDegrees);
        Assert.Equal(45, plan_space.RotationAngle, 3);
        Assert.Equal("45°", plan_space.RotationLabel);
        Assert.True(plan_space.HasUncommittedLayout);

        plan_space.ApplyRotation(390);
        Assert.Equal(30m, plan_space.RotationYDegrees);

        plan_space.ApplyRotation(-30);
        Assert.Equal(330m, plan_space.RotationYDegrees);
    }

    [Fact]
    public void MarkLayoutCommittedAndRevertLayout_RestoreTheWholeLayout()
    {
        var plan_space = CreatePlanSpace("#224488", width: 100, depth: 80);
        plan_space.ApplyScale(0.4);
        plan_space.ApplyLayout(50, 60, 120, 90, 15);
        plan_space.MarkLayoutCommitted();

        Assert.False(plan_space.HasUncommittedLayout);

        plan_space.ApplyResize(200, 200, 300, 300);
        plan_space.ApplyRotation(180);
        Assert.True(plan_space.HasUncommittedLayout);

        plan_space.RevertLayout();

        Assert.Equal(50m, plan_space.PositionX);
        Assert.Equal(60m, plan_space.PositionZ);
        Assert.Equal(120m, plan_space.WidthCentimeters);
        Assert.Equal(90m, plan_space.DepthCentimeters);
        Assert.Equal(15m, plan_space.RotationYDegrees);
        Assert.False(plan_space.HasUncommittedLayout);
    }

    [Fact]
    public void AcceptsItems_DependsOnTheSpaceType()
    {
        Assert.True(CreatePlanSpace("#224488", width: 100, depth: 80).AcceptsItems);
        Assert.True(CreatePlanSpaceOfType(SpaceType.Shelf).AcceptsItems);
        Assert.True(CreatePlanSpaceOfType(SpaceType.Box).AcceptsItems);
        Assert.False(CreatePlanSpaceOfType(SpaceType.Home).AcceptsItems);
    }

    [Fact]
    public void IsDropTarget_NotifiesTheChange()
    {
        var plan_space = CreatePlanSpace("#224488", width: 100, depth: 80);
        var changes = 0;
        plan_space.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PlanSpaceViewModel.IsDropTarget))
            {
                changes++;
            }
        };

        plan_space.IsDropTarget = true;
        plan_space.IsDropTarget = true;
        plan_space.IsDropTarget = false;

        Assert.False(plan_space.IsDropTarget);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void IsSearchResult_NotifiesTheChange()
    {
        var plan_space = CreatePlanSpace("#224488", width: 100, depth: 80);
        var changes = 0;
        plan_space.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PlanSpaceViewModel.IsSearchResult))
            {
                changes++;
            }
        };

        plan_space.IsSearchResult = true;
        plan_space.IsSearchResult = true;
        plan_space.IsSearchResult = false;

        Assert.False(plan_space.IsSearchResult);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void IsSelected_TogglesTheSelectionFlag()
    {
        var plan_space = CreatePlanSpace("#224488", width: 100, depth: 80);

        Assert.False(plan_space.IsSelected);

        plan_space.IsSelected = true;
        Assert.True(plan_space.IsSelected);

        plan_space.IsSelected = false;
        Assert.False(plan_space.IsSelected);
    }

    private static PlanSpaceViewModel CreatePlanSpace(
        string color,
        decimal width,
        decimal depth) =>
        new(new PlanSpaceGeometry(
            Guid.NewGuid(),
            "Cocina",
            SpaceType.Room,
            color,
            0,
            0,
            width,
            depth,
            0m,
            1));

    private static PlanSpaceViewModel CreatePlanSpaceOfType(SpaceType type) =>
        new(new PlanSpaceGeometry(
            Guid.NewGuid(),
            "Espacio",
            type,
            "#224488",
            0,
            0,
            100,
            80,
            0m,
            1));
}
