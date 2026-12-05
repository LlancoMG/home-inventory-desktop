using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanWallOpeningTests
{
    [Fact]
    public void Calculate_TwoPointsOnSameWall_UsesTheSelectedWidthAndDoorHeight()
    {
        var wall = CreateWall(0, 0, 400, 0);
        var room = CreateRoom([wall]);
        var start = PlanWallOpeningPlacementCalculator.ResolveEndpoint(
            100,
            0,
            [room],
            scale: 1,
            origin_x: 0,
            origin_y: 0);

        var placement = PlanWallOpeningPlacementCalculator.Calculate(
            Assert.IsType<PlanWallOpeningEndpoint>(start),
            220,
            0,
            scale: 1,
            origin_x: 0,
            origin_y: 0);

        Assert.True(placement.IsValid);
        Assert.Equal(room.SpaceId, placement.RoomId);
        Assert.NotNull(placement.Target);
        Assert.Equal(100m, placement.Target!.DoorOffset);
        Assert.Equal(120m, placement.Target.DoorWidth);
        Assert.Equal(210m, placement.Target.DoorHeight);
        Assert.Equal(100, placement.Preview.X1);
        Assert.Equal(220, placement.Preview.X2);
    }

    [Fact]
    public void Calculate_RejectsEndpointsThatDoNotShareAWall()
    {
        var room = CreateRoom([CreateWall(0, 0, 400, 0)]);
        var start = PlanWallOpeningPlacementCalculator.ResolveEndpoint(
            100,
            0,
            [room],
            scale: 1,
            origin_x: 0,
            origin_y: 0);

        var placement = PlanWallOpeningPlacementCalculator.Calculate(
            Assert.IsType<PlanWallOpeningEndpoint>(start),
            220,
            100,
            scale: 1,
            origin_x: 0,
            origin_y: 0);

        Assert.False(placement.IsValid);
        Assert.Null(placement.Target);
        Assert.Contains("misma pared", placement.Hint);
    }

    [Fact]
    public async Task PlaceOpening_TwoClicks_CreatesOnlyAnOpeningAndUndoRestoresTheWall()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var before = await context.Service.GetSpaceContentsAsync(room_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Opening");

        var scale = view_model.PlanPixelScale;
        var start_x = view_model.PlanOriginX + (100 * scale);
        var wall_y = view_model.PlanOriginY;
        var end_x = view_model.PlanOriginX + (220 * scale);

        await view_model.PlaceWallOpeningAtAsync(start_x, wall_y);
        Assert.True(view_model.HasWallOpeningStart);
        Assert.Equal(PlanToolKind.Opening, view_model.ActivePlanTool);

        view_model.PreviewWallOpeningAt(end_x, wall_y);
        Assert.True(view_model.HasDoorPreview);
        Assert.True(view_model.IsDoorPreviewValid);

        await view_model.PlaceWallOpeningAtAsync(end_x, wall_y);

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Equal(4, saved.Value!.Count);
        var wall = Assert.Single(saved.Value!, item => item.Doors.Count > 0);
        Assert.Equal(8m, wall.Thickness);
        var opening = Assert.Single(wall.Doors);
        Assert.True(opening.IsOpening);
        Assert.Equal(100m, opening.OffsetCentimeters);
        Assert.Equal(120m, opening.Width);
        Assert.Equal(210m, opening.Height);
        Assert.Empty(view_model.PlanDoors);
        Assert.NotEmpty(view_model.PlanWalls);

        var after = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.Equal(before.Value!.Space, after.Value!.Space);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));
        await view_model.UndoPlanCommand.ExecuteAsync();

        var undone = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(undone.IsSuccess);
        Assert.Equal(4, undone.Value!.Count);
        Assert.All(undone.Value!, item => Assert.Empty(item.Doors));
    }

    [Fact]
    public async Task PlaceOpening_WithoutAnExistingWall_DoesNotCreateOne()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.Service.SaveSpaceOpeningsAsync(new SaveSpaceOpeningsCommand(room_id, []));
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Opening");

        await view_model.PlaceWallOpeningAtAsync(
            view_model.PlanOriginX + (50 * view_model.PlanPixelScale),
            view_model.PlanOriginY + (50 * view_model.PlanPixelScale));

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Empty(saved.Value!);
        Assert.False(view_model.HasWallOpeningStart);
        Assert.Contains("pared existente", view_model.DoorPlacementHint);
    }

    [Fact]
    public void PlanDrawing_LeavesTheOpeningAsAnUnmarkedGap()
    {
        var wall = CreateWall(0, 0, 400, 0) with
        {
            Doors = [new SpaceDoorDto(Guid.NewGuid(), 100, 120, 210, IsOpening: true)]
        };

        var geometry = PlanOpeningsBuilder.Build([wall], scale: 0.5, origin_x: 0, origin_y: 0);

        Assert.Equal(2, geometry.Walls.Count);
        Assert.Empty(geometry.Doors);
        Assert.Equal(50, geometry.Walls[0].X2);
        Assert.Equal(110, geometry.Walls[1].X1);
    }

    private static PlanDoorRoom CreateRoom(IReadOnlyList<SpaceWallDto> walls) =>
        new(
            Guid.NewGuid(),
            "Sala",
            SpaceType.Room,
            0,
            0,
            400,
            300,
            0,
            SpaceShapeKind.Rectangle,
            string.Empty,
            walls);

    private static SpaceWallDto CreateWall(
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z) =>
        new(Guid.NewGuid(), start_x, start_z, end_x, end_z, 12, 250, []);
}
