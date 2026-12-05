using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanDoorToolTests
{
    [Fact]
    public async Task Preview_OnTheBorder_ShowsAValidGreenDoor()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        view_model.ActivatePlanToolCommand.Execute("Door");
        var room = Assert.Single(view_model.PlanSpaces);

        view_model.PreviewDoorPlacementAt(
            room.Left + (room.Width / 2),
            room.Top);

        Assert.True(view_model.HasDoorPreview);
        Assert.True(view_model.IsDoorPreviewValid);
        Assert.True(room.IsDoorPlacementTarget);
        Assert.True(room.IsDoorPlacementInvalid);
        Assert.True(view_model.DoorPreviewX2 > view_model.DoorPreviewX1);
        Assert.Equal(view_model.DoorPreviewY1, view_model.DoorPreviewY2);
        Assert.Contains("Puerta de 80 cm", view_model.DoorPlacementHint);
    }

    [Fact]
    public async Task Preview_WithoutTheDoorTool_DoesNothing()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var room = Assert.Single(view_model.PlanSpaces);

        view_model.PreviewDoorPlacementAt(
            room.Left + (room.Width / 2),
            room.Top);

        Assert.False(view_model.HasDoorPreview);
        Assert.False(room.IsDoorPlacementTarget);
        Assert.Empty(view_model.DoorPlacementHint);
    }

    [Fact]
    public async Task Preview_InsideTheRoom_ShowsAnInvalidDoor()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        view_model.ActivatePlanToolCommand.Execute("Door");
        var room = Assert.Single(view_model.PlanSpaces);

        view_model.PreviewDoorPlacementAt(
            room.Left + (room.Width / 2),
            room.Top + (room.Height / 2));

        Assert.True(view_model.HasDoorPreview);
        Assert.False(view_model.IsDoorPreviewValid);
        Assert.False(room.IsDoorPlacementTarget);
        Assert.Contains("interior", view_model.DoorPlacementHint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ActivateDoorTool_MarksTheRoomInteriorsAndClearsThemOnExit()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var room = Assert.Single(view_model.PlanSpaces);

        view_model.ActivatePlanToolCommand.Execute("Door");

        Assert.True(view_model.IsDoorToolActive);
        Assert.True(room.IsDoorPlacementInvalid);
        Assert.Contains("zonas rojas", view_model.PlanToolHint);

        view_model.ActivatePlanToolCommand.Execute("Select");

        Assert.False(room.IsDoorPlacementInvalid);
        Assert.False(view_model.HasDoorPreview);
        Assert.Empty(view_model.DoorPlacementHint);
    }

    [Fact]
    public async Task PlaceDoor_CreatesAWallOnTheRoomBorder()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        view_model.ActivatePlanToolCommand.Execute("Door");
        var room = Assert.Single(view_model.PlanSpaces);

        await view_model.PlaceDoorAtAsync(
            room.Left + (room.Width / 2),
            room.Top);

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Equal(4, saved.Value!.Count);
        var wall = Assert.Single(saved.Value!, item => item.Doors.Count > 0);
        var door = Assert.Single(wall.Doors);
        Assert.Equal(80m, door.Width);
        Assert.Equal(210m, door.Height);

        var reloaded_room = Assert.Single(view_model.PlanSpaces);
        Assert.Single(reloaded_room.Doors);
        Assert.NotEmpty(reloaded_room.WallLines);
        Assert.True(reloaded_room.IsDoorPlacementInvalid);
        Assert.Contains("Puerta colocada", view_model.StatusMessage);
    }

    [Fact]
    public async Task PlaceDoor_ReusesTheWallThatAlreadyCoversTheBorder()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.Service.SaveSpaceOpeningsAsync(new SaveSpaceOpeningsCommand(
            room_id,
            [new SpaceWallInput(0, 0, 400, 0, 12, 250)]));
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        view_model.ActivatePlanToolCommand.Execute("Door");
        var room = Assert.Single(view_model.PlanSpaces);

        await view_model.PlaceDoorAtAsync(
            room.Left + (room.Width / 2),
            room.Top);

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        var wall = Assert.Single(saved.Value!);
        Assert.Equal(12m, wall.Thickness);
        Assert.Single(wall.Doors);
    }

    [Fact]
    public async Task PlaceDoor_InsideTheViewedRoom_UsesItsVisibleBorder()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.Service.SaveSpaceOpeningsAsync(new SaveSpaceOpeningsCommand(
            room_id,
            [new SpaceWallInput(0, 0, 400, 0, 8, 250)]));
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Door");

        Assert.True(view_model.HasDoorInvalidArea);
        Assert.NotNull(view_model.DoorInvalidAreaGeometry);
        Assert.Empty(view_model.PlanSpaces);

        var scale = view_model.PlanPixelScale;
        await view_model.PlaceDoorAtAsync(
            view_model.PlanOriginX + (200 * scale),
            view_model.PlanOriginY);

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        var wall = Assert.Single(saved.Value!);
        Assert.Single(wall.Doors);
        Assert.Single(view_model.PlanDoors);
        Assert.Equal(2, view_model.PlanWalls.Count);
    }

    [Fact]
    public async Task PlaceDoor_OverAnExistingDoor_RemovesItAndUndoRestoresIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.Service.SaveSpaceOpeningsAsync(new SaveSpaceOpeningsCommand(
            room_id,
            [new SpaceWallInput(
                0,
                0,
                400,
                0,
                8,
                250,
                [new SpaceDoorInput(160, 80, 210)])]));
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        view_model.ActivatePlanToolCommand.Execute("Door");
        var room = Assert.Single(view_model.PlanSpaces);

        view_model.PreviewDoorPlacementAt(
            room.Left + (room.Width / 2),
            room.Top);

        Assert.True(view_model.IsDoorPreviewRemoval);
        Assert.Contains("eliminarla", view_model.DoorPlacementHint);

        await view_model.PlaceDoorAtAsync(
            room.Left + (room.Width / 2),
            room.Top);

        var removed = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(removed.IsSuccess);
        Assert.Empty(removed.Value!);
        Assert.Contains("Puerta quitada", view_model.StatusMessage);
        Assert.Empty(Assert.Single(view_model.PlanSpaces).Doors);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));

        await view_model.UndoPlanCommand.ExecuteAsync();

        var restored = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(restored.IsSuccess);
        var restored_wall = Assert.Single(restored.Value!);
        var restored_door = Assert.Single(restored_wall.Doors);
        Assert.Equal(160m, restored_door.OffsetCentimeters);
        Assert.Single(Assert.Single(view_model.PlanSpaces).Doors);

        await view_model.RedoPlanCommand.ExecuteAsync();

        var removed_again = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(removed_again.IsSuccess);
        Assert.Empty(removed_again.Value!);
    }

    [Fact]
    public async Task PlaceDoor_OverOneOfTwoDoors_KeepsTheWall()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.Service.SaveSpaceOpeningsAsync(new SaveSpaceOpeningsCommand(
            room_id,
            [new SpaceWallInput(
                0,
                0,
                400,
                0,
                8,
                250,
                [new SpaceDoorInput(60, 80, 210), new SpaceDoorInput(260, 80, 210)])]));
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        view_model.ActivatePlanToolCommand.Execute("Door");
        var room = Assert.Single(view_model.PlanSpaces);

        await view_model.PlaceDoorAtAsync(
            room.Left + (room.Width * 0.75),
            room.Top);

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        var wall = Assert.Single(saved.Value!);
        var door = Assert.Single(wall.Doors);
        Assert.Equal(60m, door.OffsetCentimeters);
        Assert.Contains("Puerta quitada", view_model.StatusMessage);
    }

    [Fact]
    public async Task Undo_WhenTheSpaceWasDeletedOutsideThePlan_KeepsTheHistory()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        view_model.ActivatePlanToolCommand.Execute("Door");
        var room = Assert.Single(view_model.PlanSpaces);

        await view_model.PlaceDoorAtAsync(
            room.Left + (room.Width / 2),
            room.Top);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));

        var delete_result = await context.Service.DeleteSpaceAsync(room_id, cascade: false);
        Assert.True(delete_result.IsSuccess, delete_result.Error?.Message);

        await view_model.UndoPlanCommand.ExecuteAsync();

        Assert.True(view_model.UndoPlanCommand.CanExecute(null));
        Assert.False(string.IsNullOrWhiteSpace(view_model.StatusMessage));
    }

    [Fact]
    public async Task PlaceDoor_OutsideTheDoorTool_DoesNothing()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var room = Assert.Single(view_model.PlanSpaces);

        await view_model.PlaceDoorAtAsync(
            room.Left + (room.Width / 2),
            room.Top);

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Equal(4, saved.Value!.Count);
        Assert.False(view_model.HasDoorPreview);
        Assert.Equal(PlanToolKind.Select, view_model.ActivePlanTool);
    }
}
