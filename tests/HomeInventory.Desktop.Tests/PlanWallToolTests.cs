using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PlanWallToolTests
{
    [Fact]
    public async Task PlaceWall_WithTwoClicks_CreatesTheWallAndCanUndoIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Wall");

        var scale = view_model.PlanPixelScale;
        var start_x = view_model.PlanOriginX + (50 * scale);
        var start_y = view_model.PlanOriginY + (50 * scale);
        var end_x = view_model.PlanOriginX + (250 * scale);
        var end_y = view_model.PlanOriginY + (50 * scale);

        await view_model.PlaceWallAtAsync(start_x, start_y);

        Assert.True(view_model.HasWallStart);
        Assert.Equal(PlanToolKind.Wall, view_model.ActivePlanTool);

        view_model.PreviewWallAt(end_x, end_y);

        Assert.True(view_model.HasWallPreview);
        Assert.True(view_model.IsWallPreviewValid);
        Assert.Equal("200 cm", view_model.WallPreviewLengthLabel);
        Assert.Equal("0°", view_model.WallPreviewAngleLabel);
        Assert.Equal(start_x, view_model.WallPreviewX1, precision: 6);
        Assert.Equal(end_x, view_model.WallPreviewX2, precision: 6);

        await view_model.PlaceWallAtAsync(end_x, end_y);

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Equal(5, saved.Value!.Count);
        var wall = Assert.Single(saved.Value!, item => item.StartX == 50 && item.StartZ == 50);
        Assert.Equal(50m, wall.StartX);
        Assert.Equal(50m, wall.StartZ);
        Assert.Equal(250m, wall.EndX);
        Assert.Equal(50m, wall.EndZ);
        Assert.Equal(8m, wall.Thickness);
        Assert.Equal(250m, wall.Height);
        Assert.True(view_model.HasWallStart);
        Assert.Contains("continúa", view_model.WallPlacementHint, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Pared de 200 cm", view_model.StatusMessage);
        Assert.NotEmpty(view_model.PlanWalls);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));

        await view_model.UndoPlanCommand.ExecuteAsync();

        var undone = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(undone.IsSuccess);
        Assert.Equal(4, undone.Value!.Count);

        await view_model.RedoPlanCommand.ExecuteAsync();

        var redone = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(redone.IsSuccess);
        Assert.Equal(5, redone.Value!.Count);
    }

    [Fact]
    public async Task PlaceWall_JoinsBothClicksToTheExistingWall()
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
        view_model.ActivatePlanToolCommand.Execute("Wall");

        var scale = view_model.PlanPixelScale;
        var origin_x = view_model.PlanOriginX;
        var origin_y = view_model.PlanOriginY;

        // Primer clic a 1 cm del extremo derecho: debe unirse al extremo.
        await view_model.PlaceWallAtAsync(
            origin_x + (401 * scale),
            origin_y + (1 * scale));

        Assert.True(view_model.HasWallStart);
        Assert.Contains("unido", view_model.WallPlacementHint, StringComparison.OrdinalIgnoreCase);

        // Segundo clic a 2 cm del cuerpo de la pared: debe proyectarse en ella.
        view_model.PreviewWallAt(
            origin_x + (200 * scale),
            origin_y + (2 * scale));

        Assert.True(view_model.HasWallPreview);
        Assert.Equal("200 cm", view_model.WallPreviewLengthLabel);
        Assert.Equal("180°", view_model.WallPreviewAngleLabel);

        await view_model.PlaceWallAtAsync(
            origin_x + (200 * scale),
            origin_y + (2 * scale));

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Equal(2, saved.Value!.Count);
        Assert.Contains(
            saved.Value!,
            wall => wall.StartX == 400
                && wall.StartZ == 0
                && wall.EndX == 200
                && wall.EndZ == 0);
        Assert.False(view_model.HasWallStart);
    }

    [Fact]
    public async Task PreviewWall_BeforeTheFirstClick_ShowsTheStartHint()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Wall");

        view_model.PreviewWallAt(
            view_model.PlanOriginX + (100 * view_model.PlanPixelScale),
            view_model.PlanOriginY + (100 * view_model.PlanPixelScale));

        Assert.False(view_model.HasWallPreview);
        Assert.False(view_model.HasWallStart);
        Assert.Contains("inicio", view_model.WallPlacementHint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CancelWallDraft_ClearsTheStart()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Wall");

        await view_model.PlaceWallAtAsync(
            view_model.PlanOriginX + (50 * view_model.PlanPixelScale),
            view_model.PlanOriginY + (50 * view_model.PlanPixelScale));

        Assert.True(view_model.HasWallStart);

        view_model.CancelWallDraft();

        Assert.False(view_model.HasWallStart);
        Assert.False(view_model.HasWallPreview);
    }

    [Fact]
    public async Task PlaceWall_TooShort_DoesNotSaveAndKeepsTheStart()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Wall");

        var scale = view_model.PlanPixelScale;
        await view_model.PlaceWallAtAsync(
            view_model.PlanOriginX + (50 * scale),
            view_model.PlanOriginY + (50 * scale));
        await view_model.PlaceWallAtAsync(
            view_model.PlanOriginX + (55 * scale),
            view_model.PlanOriginY + (50 * scale));

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Equal(4, saved.Value!.Count);
        Assert.True(view_model.HasWallStart);
        Assert.False(view_model.IsWallPreviewValid);
        Assert.Contains("al menos 10 cm", view_model.StatusMessage);
    }

    [Theory]
    [InlineData(SpaceShapeKind.Ellipse, "")]
    [InlineData(SpaceShapeKind.Polygon, "0,0;1,0;1,0.6;0.4,0.6;0.4,1;0,1")]
    public async Task PlaceWall_InNonRectangularRooms_SavesTheWall(
        SpaceShapeKind shape_kind,
        string shape_points)
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(
            home_id,
            shape_kind: shape_kind,
            shape_points: shape_points);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Wall");

        var scale = view_model.PlanPixelScale;
        var origin_x = view_model.PlanOriginX;
        var origin_y = view_model.PlanOriginY;

        await view_model.PlaceWallAtAsync(
            origin_x + (100 * scale),
            origin_y + (100 * scale));
        await view_model.PlaceWallAtAsync(
            origin_x + (300 * scale),
            origin_y + (100 * scale));

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Equal(shape_kind == SpaceShapeKind.Ellipse ? 52 : 7, saved.Value!.Count);
        var wall = Assert.Single(saved.Value!, item => item.StartX == 100 && item.StartZ == 100);
        Assert.Equal(100m, wall.StartX);
        Assert.Equal(100m, wall.StartZ);
        Assert.Equal(300m, wall.EndX);
        Assert.Equal(100m, wall.EndZ);
        Assert.Contains("Pared de 200 cm", view_model.StatusMessage);
    }

    [Fact]
    public async Task PlaceWall_OutsideTheWallTool_DoesNothing()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);

        await view_model.PlaceWallAtAsync(
            view_model.PlanOriginX + (50 * view_model.PlanPixelScale),
            view_model.PlanOriginY + (50 * view_model.PlanPixelScale));

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Equal(4, saved.Value!.Count);
        Assert.Equal(PlanToolKind.Select, view_model.ActivePlanTool);
        Assert.False(view_model.HasWallStart);
    }

    [Fact]
    public async Task PlaceWall_AfterAnUnjoinedWall_ContinuesFromTheEnd()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Wall");

        var scale = view_model.PlanPixelScale;
        var origin_x = view_model.PlanOriginX;
        var origin_y = view_model.PlanOriginY;

        await view_model.PlaceWallAtAsync(origin_x + (50 * scale), origin_y + (50 * scale));
        await view_model.PlaceWallAtAsync(origin_x + (250 * scale), origin_y + (50 * scale));

        Assert.True(view_model.HasWallStart);
        Assert.Equal(origin_x + (250 * scale) - 5, view_model.WallStartMarkerX, precision: 6);

        await view_model.PlaceWallAtAsync(origin_x + (250 * scale), origin_y + (250 * scale));

        var saved = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(saved.IsSuccess);
        Assert.Equal(6, saved.Value!.Count);
        Assert.Contains(
            saved.Value!,
            wall => wall.StartX == 250
                && wall.StartZ == 50
                && wall.EndX == 250
                && wall.EndZ == 250);
        Assert.True(view_model.HasWallStart);
    }

    [Fact]
    public async Task PreviewWall_ChangesDirectionOnlyAfterTwoGridSquares()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Wall");

        var scale = view_model.PlanPixelScale;
        var origin_x = view_model.PlanOriginX;
        var origin_y = view_model.PlanOriginY;
        var threshold = view_model.PlanGridStepCentimeters * 2;

        await view_model.PlaceWallAtAsync(
            origin_x + (100 * scale),
            origin_y + (100 * scale));
        view_model.PreviewWallAt(
            origin_x + (300 * scale),
            origin_y + (100 * scale));

        // Una desviación menor que dos cuadrículas mantiene la línea recta.
        view_model.PreviewWallAt(
            origin_x + (300 * scale),
            origin_y + ((100 + (threshold * 0.4)) * scale));

        Assert.Equal(origin_y + (100 * scale), view_model.WallPreviewY2, precision: 6);
        Assert.Equal("0°", view_model.WallPreviewAngleLabel);

        // Al superar las dos cuadrículas la pared cambia de dirección.
        view_model.PreviewWallAt(
            origin_x + (300 * scale),
            origin_y + ((100 + (threshold * 1.5)) * scale));

        Assert.Equal(
            origin_y + ((100 + (threshold * 1.5)) * scale),
            view_model.WallPreviewY2,
            precision: 6);
        Assert.NotEqual("0°", view_model.WallPreviewAngleLabel);
    }

    [Fact]
    public async Task CancelWallDraft_WhenChangingTheTool_DiscardsTheChain()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.ActivatePlanToolCommand.Execute("Wall");

        var scale = view_model.PlanPixelScale;
        await view_model.PlaceWallAtAsync(
            view_model.PlanOriginX + (50 * scale),
            view_model.PlanOriginY + (50 * scale));
        await view_model.PlaceWallAtAsync(
            view_model.PlanOriginX + (250 * scale),
            view_model.PlanOriginY + (50 * scale));

        Assert.True(view_model.HasWallStart);

        view_model.ActivatePlanToolCommand.Execute("Select");

        Assert.False(view_model.HasWallStart);
        Assert.False(view_model.HasWallPreview);
    }

    [Fact]
    public async Task SpaceDraft_Rectangle_DragDefinesTheSizeAndOpensTheEditor()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        view_model.ActivatePlanToolCommand.Execute("Rectangle");

        var scale = view_model.PlanPixelScale;
        var origin_x = view_model.PlanOriginX;
        var origin_y = view_model.PlanOriginY;
        var start_x = origin_x + (600 * scale);
        var start_y = origin_y + (600 * scale);
        var end_x = origin_x + (900 * scale);
        var end_y = origin_y + (800 * scale);

        view_model.BeginSpaceDraftAt(start_x, start_y, SpaceShapeKind.Rectangle);
        view_model.UpdateSpaceDraftAt(end_x, end_y);

        Assert.True(view_model.HasSpaceDraft);
        Assert.True(view_model.IsSpaceDraftValid);
        Assert.Contains("300", view_model.SpaceDraftLabel);
        Assert.Contains("200", view_model.SpaceDraftLabel);

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Room,
            "Estudio",
            string.Empty,
            "#4466AA",
            300,
            250,
            200,
            600,
            600,
            home_id,
            SpaceShapeKind.Rectangle));
        var created_id = await view_model.CompleteSpaceDraftAtAsync(end_x, end_y);

        Assert.NotNull(created_id);
        Assert.False(view_model.HasSpaceDraft);
        var editor_context = Assert.IsType<SpaceEditorContext>(context.Dialogs.LastSpaceContext);
        Assert.Equal(SpaceShapeKind.Rectangle, editor_context.SuggestedShapeKind);
        Assert.Equal(300, editor_context.SuggestedWidth);
        Assert.Equal(200, editor_context.SuggestedDepth);
        Assert.Equal(600, editor_context.SuggestedPositionX);
        Assert.Equal(600, editor_context.SuggestedPositionZ);
    }

    [Fact]
    public async Task SpaceDraft_Polygon_AddsVerticesAndClosesWithTheEditor()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        view_model.ActivatePlanToolCommand.Execute("Polygon");

        var scale = view_model.PlanPixelScale;
        var origin_x = view_model.PlanOriginX;
        var origin_y = view_model.PlanOriginY;
        await view_model.AddPolygonDraftPointAtAsync(
            origin_x + (600 * scale),
            origin_y + (600 * scale));
        await view_model.AddPolygonDraftPointAtAsync(
            origin_x + (900 * scale),
            origin_y + (600 * scale));
        await view_model.AddPolygonDraftPointAtAsync(
            origin_x + (900 * scale),
            origin_y + (800 * scale));
        await view_model.AddPolygonDraftPointAtAsync(
            origin_x + (600 * scale),
            origin_y + (800 * scale));

        Assert.True(view_model.HasSpaceDraft);
        Assert.True(view_model.IsSpaceDraftValid);
        Assert.Contains("4 punto", view_model.SpaceDraftLabel);

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Room,
            "Patio",
            string.Empty,
            "#4466AA",
            300,
            250,
            200,
            600,
            600,
            home_id,
            SpaceShapeKind.Polygon,
            "0,0;1,0;1,1;0,1"));
        var created_id = await view_model.CompletePolygonDraftAsync();

        Assert.NotNull(created_id);
        Assert.False(view_model.HasSpaceDraft);
        var editor_context = Assert.IsType<SpaceEditorContext>(context.Dialogs.LastSpaceContext);
        Assert.Equal(SpaceShapeKind.Polygon, editor_context.SuggestedShapeKind);
        Assert.Equal(300, editor_context.SuggestedWidth);
        Assert.Equal(200, editor_context.SuggestedDepth);
        Assert.Equal("0,0;1,0;1,1;0,1", editor_context.SuggestedShapePoints);
    }

    [Fact]
    public async Task SpaceDraft_WhenChangingTheTool_DiscardsTheDraft()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        view_model.ActivatePlanToolCommand.Execute("Rectangle");
        view_model.BeginSpaceDraftAt(100, 100, SpaceShapeKind.Rectangle);
        view_model.UpdateSpaceDraftAt(200, 200);

        Assert.True(view_model.IsSpaceDraftActive);

        view_model.ActivatePlanToolCommand.Execute("Select");

        Assert.False(view_model.IsSpaceDraftActive);
        Assert.False(view_model.HasSpaceDraft);
    }

    [Fact]
    public async Task PlaceWalls_ClosedLoop_CreatesChildRoomAndMovesTheWalls()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        view_model.ActivatePlanToolCommand.Execute("Wall");

        var scale = view_model.PlanPixelScale;
        var origin_x = view_model.PlanOriginX;
        var origin_y = view_model.PlanOriginY;

        await view_model.PlaceWallAtAsync(origin_x + (100 * scale), origin_y + (100 * scale));
        await view_model.PlaceWallAtAsync(origin_x + (300 * scale), origin_y + (100 * scale));
        await view_model.PlaceWallAtAsync(origin_x + (300 * scale), origin_y + (300 * scale));

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Room,
            "Sala cerrada",
            string.Empty,
            "#4466AA",
            200,
            250,
            200,
            100,
            100,
            home_id,
            SpaceShapeKind.Polygon,
            "0,0;1,0;1,1"));
        await view_model.PlaceWallAtAsync(origin_x + (100 * scale), origin_y + (100 * scale));

        var layout = await context.Service.GetSpaceLayoutAsync(home_id);
        Assert.True(layout.IsSuccess);
        var room = Assert.Single(layout.Value!, item => item.Name == "Sala cerrada");
        Assert.Equal(SpaceType.Room, room.Type);
        Assert.Equal(SpaceShapeKind.Polygon, room.ShapeKind);

        var parent_walls = await context.Service.GetSpaceOpeningsAsync(home_id);
        Assert.True(parent_walls.IsSuccess);
        Assert.Empty(parent_walls.Value!);

        var room_walls = await context.Service.GetSpaceOpeningsAsync(room.Id);
        Assert.True(room_walls.IsSuccess);
        Assert.Equal(3, room_walls.Value!.Count);
        Assert.Contains(
            room_walls.Value!,
            wall => wall.StartX == 0
                && wall.StartZ == 0
                && wall.EndX == 200
                && wall.EndZ == 0);
        Assert.False(view_model.HasWallStart);
    }

    [Fact]
    public async Task EditWallEndpoint_PersistsTheChangeAndKeepsItsOpening()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var opening = new SpaceDoorInput(100, 120, 210, IsOpening: true);
        var save = await context.Service.SaveSpaceOpeningsAsync(new SaveSpaceOpeningsCommand(
            room_id,
            [new SpaceWallInput(0, 50, 400, 50, 12, 250, [opening])]));
        Assert.True(save.IsSuccess);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.SelectPlanWall(0);
        Assert.Equal(2, view_model.PlanWallHandles.Count);

        view_model.BeginPlanWallEndpointEdit(0, is_start: true);
        view_model.PreviewPlanWallEndpoint(
            view_model.PlanOriginX + (20 * view_model.PlanPixelScale),
            view_model.PlanOriginY + (50 * view_model.PlanPixelScale));
        await view_model.CommitPlanWallEndpointEditAsync();

        var updated = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(updated.IsSuccess);
        var wall = Assert.Single(updated.Value!);
        Assert.Equal(20m, wall.StartX);
        Assert.Equal(50m, wall.StartZ);
        Assert.True(Assert.Single(wall.Doors).IsOpening);

        await view_model.UndoPlanCommand.ExecuteAsync();
        var undone = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(undone.IsSuccess);
        Assert.Equal(0m, Assert.Single(undone.Value!).StartX);
        Assert.True(Assert.Single(Assert.Single(undone.Value!).Doors).IsOpening);
    }

    [Fact]
    public async Task DeleteSelectedWall_RemovesItAndUndoRestoresItsDoor()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var save = await context.Service.SaveSpaceOpeningsAsync(new SaveSpaceOpeningsCommand(
            room_id,
            [
                new SpaceWallInput(
                    0,
                    50,
                    400,
                    50,
                    12,
                    250,
                    [new SpaceDoorInput(100, 80, 210)])
            ]));
        Assert.True(save.IsSuccess);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        view_model.SelectPlanWall(0);
        await view_model.DeleteSelectedPlanWallAsync();

        var deleted = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(deleted.IsSuccess);
        Assert.Empty(deleted.Value!);

        await view_model.UndoPlanCommand.ExecuteAsync();
        var restored = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(restored.IsSuccess);
        Assert.Single(restored.Value!);
        Assert.Equal(80m, Assert.Single(Assert.Single(restored.Value!).Doors).Width);
    }

    [Fact]
    public async Task PlanWallColor_InheritsTheViewedSpaceColor()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var save = await context.Service.SaveSpaceOpeningsAsync(new SaveSpaceOpeningsCommand(
            room_id,
            [new SpaceWallInput(0, 0, 200, 0, 8, 250)]));
        Assert.True(save.IsSuccess);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);

        Assert.Equal("#4466AA", Assert.Single(view_model.PlanWalls).Color);
    }
}
