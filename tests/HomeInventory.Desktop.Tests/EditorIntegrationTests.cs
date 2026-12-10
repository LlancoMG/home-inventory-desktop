using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Pruebas integrales del editor (T-9.12): recorren flujos completos de 2D y
/// 3D contra la base SQLCipher real y comprueban lo guardado, el historial
/// compartido y que ambas vistas muestren lo mismo.
/// </summary>
public sealed class EditorIntegrationTests
{
    [Fact]
    public async Task PlanMoveResizeAndRotate_PersistAndUndoRedoRestoreTheDatabase()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);

        Assert.True(await view_model.MovePlanSpaceAsync(FindPlanSpace(view_model, room_id), 300, 200));
        Assert.True(await view_model.ResizePlanSpaceAsync(FindPlanSpace(view_model, room_id), 300, 200, 500, 350));
        Assert.True(await view_model.RotatePlanSpaceAsync(FindPlanSpace(view_model, room_id), 90));

        await AssertLayoutAsync(context, room_id, 300, 200, 500, 350, 90);

        for (var step = 0; step < 3; step++)
        {
            await view_model.UndoPlanCommand.ExecuteAsync();
        }

        await AssertLayoutAsync(context, room_id, 0, 0, 400, 400, 0);
        Assert.False(view_model.UndoPlanCommand.CanExecute(null));

        for (var step = 0; step < 3; step++)
        {
            await view_model.RedoPlanCommand.ExecuteAsync();
        }

        await AssertLayoutAsync(context, room_id, 300, 200, 500, 350, 90);
        var plan_room = FindPlanSpace(view_model, room_id);
        Assert.Equal(300m, plan_room.PositionX);
        Assert.Equal(500m, plan_room.WidthCentimeters);
        Assert.Equal(90m, plan_room.RotationYDegrees);
        Assert.False(view_model.RedoPlanCommand.CanExecute(null));
    }

    [Fact]
    public async Task PlanMove_SurvivesANewSession()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);

        Assert.True(await view_model.MovePlanSpaceAsync(FindPlanSpace(view_model, room_id), 120, 80));

        var reopened = new MainViewModel(
            context.Service,
            context.Dialogs,
            context.Theme,
            context.Clock,
            TimeSpan.Zero);
        await reopened.InitializeAsync();
        await reopened.SelectSpaceByIdAsync(home_id);

        var plan_room = FindPlanSpace(reopened, room_id);
        Assert.Equal(120m, plan_room.PositionX);
        Assert.Equal(80m, plan_room.PositionZ);
        Assert.False(reopened.UndoPlanCommand.CanExecute(null));
    }

    [Fact]
    public async Task PlanReparent_MovesTheFurnitureWithItsShelfAndUndoReturnsIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var living_id = await context.CreateRoomAsync(home_id, "Living", position_x: 600);
        var furniture_id = await context.CreateFurnitureAsync(kitchen_id);
        var shelf_id = await context.CreateShelfAsync(furniture_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);

        var furniture = FindPlanSpace(view_model, furniture_id);
        var living = FindPlanSpace(view_model, living_id);
        furniture.MoveToCentimeters(living.PositionX + 50, living.PositionZ + 60);

        Assert.True(await view_model.MovePlanSpaceToParentAsync(furniture, living));

        var moved = await FindLayoutAsync(context, furniture_id);
        Assert.Equal(living_id, moved.ParentId);
        Assert.Equal(650m, moved.AbsoluteX);
        Assert.Equal(60m, moved.AbsoluteZ);
        var shelf = await FindLayoutAsync(context, shelf_id);
        Assert.Equal(furniture_id, shelf.ParentId);
        Assert.Equal(moved.AbsoluteX, shelf.AbsoluteX);

        await view_model.UndoPlanCommand.ExecuteAsync();

        var restored = await FindLayoutAsync(context, furniture_id);
        Assert.Equal(kitchen_id, restored.ParentId);
        Assert.Equal(100m, restored.AbsoluteX);
        Assert.Equal(100m, restored.AbsoluteZ);
    }

    [Fact]
    public async Task Scene3DMove_PersistsRelativeToTheParentAndShowsInThePlan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, position_x: 200);
        var furniture_id = await context.CreateFurnitureAsync(room_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        await view_model.OpenScene3DCommand.ExecuteAsync();

        Assert.True(view_model.IsScene3DMode);
        var before = Assert.Single(view_model.Scene3DLayout, item => item.Id == furniture_id);
        Assert.Equal(300m, before.AbsoluteX);

        Assert.True(await view_model.UpdateScene3DSpaceAsync(new Scene3DSpaceTransform(
            furniture_id,
            PositionX: 350,
            PositionY: 10,
            PositionZ: 120,
            Width: 160,
            Height: 200,
            Depth: 60)));

        var saved = await FindSpaceAsync(context, furniture_id);
        Assert.Equal(150m, saved.AbsoluteX);
        Assert.Equal(10m, saved.AbsoluteY);
        Assert.Equal(120m, saved.AbsoluteZ);
        Assert.Equal(160m, saved.Width);
        var after = Assert.Single(view_model.Scene3DLayout, item => item.Id == furniture_id);
        Assert.Equal(350m, after.AbsoluteX);

        await view_model.UndoPlanCommand.ExecuteAsync();

        var undone = await FindSpaceAsync(context, furniture_id);
        Assert.Equal(100m, undone.AbsoluteX);
        Assert.Equal(0m, undone.AbsoluteY);
        Assert.Equal(150m, undone.Width);
    }

    [Fact]
    public async Task SharedHistory_UndoesA3DChangeAndThenA2DChangeInReverseOrder()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);

        Assert.True(await view_model.MovePlanSpaceAsync(FindPlanSpace(view_model, room_id), 100, 0));
        await view_model.OpenScene3DCommand.ExecuteAsync();
        // La escena debe partir de lo guardado en 2D, no de la copia anterior del diseño.
        Assert.Equal(100m, Assert.Single(view_model.Scene3DLayout, item => item.Id == room_id).AbsoluteX);
        Assert.True(await view_model.UpdateScene3DSpaceAsync(new Scene3DSpaceTransform(
            room_id,
            PositionX: 100,
            PositionY: 0,
            PositionZ: 0,
            Width: 400,
            Height: 250,
            Depth: 400)));

        Assert.Equal(250m, (await FindSpaceAsync(context, room_id)).Height);

        await view_model.UndoPlanCommand.ExecuteAsync();

        var after_first_undo = await FindSpaceAsync(context, room_id);
        Assert.Equal(300m, after_first_undo.Height);
        Assert.Equal(100m, after_first_undo.AbsoluteX);

        await view_model.UndoPlanCommand.ExecuteAsync();

        Assert.Equal(0m, (await FindSpaceAsync(context, room_id)).AbsoluteX);
        Assert.False(view_model.UndoPlanCommand.CanExecute(null));
    }

    [Fact]
    public async Task Undo_AfterTheSpaceWasDeleted_ReportsItWithoutBreakingTheEditor()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var other_room_id = await context.CreateRoomAsync(home_id, "Baño", position_x: 600);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        Assert.True(await view_model.MovePlanSpaceAsync(FindPlanSpace(view_model, room_id), 100, 50));

        var deleted = await context.Service.DeleteSpaceAsync(room_id);
        Assert.True(deleted.IsSuccess, deleted.Error?.Message);

        await view_model.UndoPlanCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        Assert.True(await view_model.MovePlanSpaceAsync(FindPlanSpace(view_model, other_room_id), 700, 0));
        Assert.Equal(700m, (await FindSpaceAsync(context, other_room_id)).AbsoluteX);
    }

    private static PlanSpaceViewModel FindPlanSpace(MainViewModel view_model, Guid space_id) =>
        Assert.Single(view_model.PlanSpaces, candidate => candidate.Id == space_id);

    private static async Task<SpaceLayoutItemDto> FindLayoutAsync(DesktopTestContext context, Guid space_id)
    {
        var layout = await context.Service.GetSpaceLayoutAsync();
        Assert.True(layout.IsSuccess, layout.Error?.Message);
        return Assert.Single(layout.Value!, item => item.Id == space_id);
    }

    /// <summary>Devuelve el espacio con su posición relativa al padre en los campos Absolute.</summary>
    private static async Task<SpaceLayoutItemDto> FindSpaceAsync(DesktopTestContext context, Guid space_id)
    {
        var space = await FindLayoutAsync(context, space_id);
        if (space.ParentId is not Guid parent_id)
        {
            return space;
        }

        // El diseño trae posiciones absolutas; el dominio guarda las relativas al padre.
        var parent = await FindLayoutAsync(context, parent_id);
        return space with
        {
            AbsoluteX = space.AbsoluteX - parent.AbsoluteX,
            AbsoluteY = space.AbsoluteY - parent.AbsoluteY,
            AbsoluteZ = space.AbsoluteZ - parent.AbsoluteZ
        };
    }

    private static async Task AssertLayoutAsync(
        DesktopTestContext context,
        Guid space_id,
        decimal position_x,
        decimal position_z,
        decimal width,
        decimal depth,
        decimal rotation_y_degrees)
    {
        var space = await FindSpaceAsync(context, space_id);
        Assert.Equal(position_x, space.AbsoluteX);
        Assert.Equal(position_z, space.AbsoluteZ);
        Assert.Equal(width, space.Width);
        Assert.Equal(depth, space.Depth);
        Assert.Equal(rotation_y_degrees, space.RotationYDegrees);
    }
}
