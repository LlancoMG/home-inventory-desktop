using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Historial unificado entre el plano 2D y el editor 3D (T-10.05): cada paso
/// tiene una descripción, el historial sobrevive a recargar el mismo nivel y
/// a pasar entre vistas, y se vacía al cambiar de nivel o borrar un espacio.
/// </summary>
public sealed class PlanHistoryDescriptionTests
{
    [Theory]
    [InlineData("Puerta colocada en «Cocina».", "Puerta colocada en «Cocina»")]
    [InlineData("  mover «Mesa»  ", "mover «Mesa»")]
    [InlineData("", PlanHistoryText.default_description)]
    [InlineData(" . ", PlanHistoryText.default_description)]
    [InlineData(null, PlanHistoryText.default_description)]
    public void Normalize_TrimsSpacesAndTheFinalPeriod(string? description, string expected)
    {
        Assert.Equal(expected, PlanHistoryText.Normalize(description));
    }

    [Fact]
    public void ToolTip_NamesTheChangeOrFallsBackToTheGenericText()
    {
        Assert.Equal("Deshacer el último cambio (Ctrl+Z)", PlanHistoryText.ToolTip("Deshacer", null, "Ctrl+Z"));
        Assert.Equal(
            "Rehacer: «Mesa» movida (Ctrl+Y)",
            PlanHistoryText.ToolTip("Rehacer", "«Mesa» movida", "Ctrl+Y"));
    }

    [Fact]
    public async Task History_ExposesTheDescriptionOfTheNextUndoAndRedo()
    {
        var history = new PlanLayoutHistory();
        var snapshot = new PlanLayoutSnapshot(Guid.NewGuid(), 0, 0, 100, 100, 0);
        var transform = new Scene3DSpaceTransform(Guid.NewGuid(), 0, 0, 0, 100, 100, 100);
        var openings = new PlanOpeningsSnapshot(Guid.NewGuid(), []);

        Assert.Null(history.UndoDescription);
        Assert.Null(history.RedoDescription);

        history.Record(new PlanLayoutCommand(snapshot, snapshot with { PositionX = 5 }, _ => Task.FromResult(true), "mover A"));
        history.Record(new Scene3DSpaceHistoryCommand(transform, transform with { Height = 50 }, _ => Task.FromResult(true), "«B» editado en 3D."));
        history.Record(new PlanOpeningsCommand(openings, openings, _ => Task.FromResult(true), "Pared eliminada."));

        Assert.Equal("Pared eliminada", history.UndoDescription);
        Assert.True(await history.UndoAsync());
        Assert.Equal("«B» editado en 3D", history.UndoDescription);
        Assert.Equal("Pared eliminada", history.RedoDescription);
        Assert.True(await history.UndoAsync());
        Assert.Equal("mover A", history.UndoDescription);
        Assert.Equal("«B» editado en 3D", history.RedoDescription);
    }

    [Fact]
    public void Commands_WithoutDescription_UseTheGenericText()
    {
        var snapshot = new PlanLayoutSnapshot(Guid.NewGuid(), 0, 0, 100, 100, 0);
        var transform = new Scene3DSpaceTransform(Guid.NewGuid(), 0, 0, 0, 100, 100, 100);
        var openings = new PlanOpeningsSnapshot(Guid.NewGuid(), []);

        Assert.Equal(
            PlanHistoryText.default_description,
            new PlanLayoutCommand(snapshot, snapshot, _ => Task.FromResult(true)).Description);
        Assert.Equal(
            PlanHistoryText.default_description,
            new Scene3DSpaceHistoryCommand(transform, transform, _ => Task.FromResult(true)).Description);
        Assert.Equal(
            PlanHistoryText.default_description,
            new PlanOpeningsCommand(openings, openings, _ => Task.FromResult(true)).Description);
    }

    [Fact]
    public async Task UndoAndRedo_ReportWhatChangedInTheStatusAndToolTips()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        Assert.Equal("Deshacer el último cambio (Ctrl+Z)", view_model.UndoPlanToolTip);

        Assert.True(await view_model.MovePlanSpaceAsync(FindPlanSpace(view_model, room_id), 100, 0));

        Assert.StartsWith("Deshacer: «Cocina»", view_model.UndoPlanToolTip);
        await view_model.UndoPlanCommand.ExecuteAsync();
        Assert.StartsWith("Deshecho: «Cocina»", view_model.StatusMessage);
        Assert.StartsWith("Rehacer: «Cocina»", view_model.RedoPlanToolTip);
        await view_model.RedoPlanCommand.ExecuteAsync();
        Assert.StartsWith("Rehecho: «Cocina»", view_model.StatusMessage);
    }

    [Fact]
    public async Task History_SurvivesDuplicatingIn3DAndSwitchingBetweenViews()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);

        Assert.True(await view_model.MovePlanSpaceAsync(FindPlanSpace(view_model, room_id), 100, 0));
        await view_model.OpenScene3DCommand.ExecuteAsync();
        Assert.True(await view_model.UpdateScene3DSpaceAsync(new Scene3DSpaceTransform(
            room_id, PositionX: 100, PositionY: 0, PositionZ: 0, Width: 400, Height: 250, Depth: 400)));
        Assert.NotNull(await view_model.DuplicateSpaceAsync(furniture_id));
        view_model.ShowPlan2DCommand.Execute(null);

        Assert.StartsWith("Deshacer: «Cocina» editado en 3D", view_model.UndoPlanToolTip);
        await view_model.UndoPlanCommand.ExecuteAsync();
        Assert.Equal(300m, (await FindLayoutAsync(context, home_id, room_id)).Height);
        await view_model.UndoPlanCommand.ExecuteAsync();
        Assert.Equal(0m, (await FindLayoutAsync(context, home_id, room_id)).AbsoluteX);
        Assert.False(view_model.UndoPlanCommand.CanExecute(null));
        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task History_IsClearedWhenAnotherLevelOpensOrASpaceIsDeleted()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var other_room_id = await context.CreateRoomAsync(home_id, "Baño", position_x: 600);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);

        Assert.True(await view_model.MovePlanSpaceAsync(FindPlanSpace(view_model, room_id), 100, 0));
        await view_model.SelectSpaceByIdAsync(room_id);
        Assert.False(view_model.UndoPlanCommand.CanExecute(null));

        await view_model.SelectSpaceByIdAsync(home_id);
        Assert.True(await view_model.MovePlanSpaceAsync(FindPlanSpace(view_model, other_room_id), 700, 0));
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));
        await view_model.DeleteSpaceByIdAsync(room_id);

        Assert.False(view_model.UndoPlanCommand.CanExecute(null));
        Assert.Equal(PlanHistoryText.ToolTip("Deshacer", null, "Ctrl+Z"), view_model.UndoPlanToolTip);
    }

    private static PlanSpaceViewModel FindPlanSpace(MainViewModel view_model, Guid space_id) =>
        Assert.Single(view_model.PlanSpaces, candidate => candidate.Id == space_id);

    private static async Task<SpaceLayoutItemDto> FindLayoutAsync(DesktopTestContext context, Guid home_id, Guid space_id)
    {
        var layout = await context.Service.GetSpaceLayoutAsync(home_id);
        Assert.True(layout.IsSuccess, layout.Error?.Message);
        return Assert.Single(layout.Value!, item => item.Id == space_id);
    }
}
