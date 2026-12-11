using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Clic sobre un sub mueble en el plano 2D, con la misma regla que la vista
/// 3D: el primer clic selecciona siempre el mueble principal y muestra su
/// contenido; los siguientes bajan un nivel por vez. Las habitaciones no
/// cuentan como nivel y la regla vale con o sin una habitación enfocada.
/// </summary>
public sealed class PlanNestedClickTests
{
    [Fact]
    public async Task ClickOnANestedSpace_SelectsTheMainFurnitureFirst_AndThenGoesDownOneLevelPerClick()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var shelf_id = await context.CreateShelfAsync(furniture_id, "Estante");
        var box_id = await context.CreateBoxAsync(shelf_id, "Caja");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var box = view_model.PlanSpaces.Single(space => space.Id == box_id);

        var first_target = view_model.ResolvePlanClickTarget(box);
        Assert.Equal(furniture_id, first_target.Id);
        view_model.SelectPlanSpace(first_target);
        await view_model.RefreshPlanSelectionContentsAsync();
        Assert.Contains("Alacena", view_model.ContentTableTitle, StringComparison.Ordinal);

        var second_target = view_model.ResolvePlanClickTarget(box);
        Assert.Equal(shelf_id, second_target.Id);
        view_model.SelectPlanSpace(second_target);

        var third_target = view_model.ResolvePlanClickTarget(box);
        Assert.Equal(box_id, third_target.Id);
        view_model.SelectPlanSpace(third_target);

        // Ya en el más interno, otro clic lo mantiene.
        Assert.Equal(box_id, view_model.ResolvePlanClickTarget(box).Id);
    }

    [Fact]
    public async Task ClickOnASubFurniture_WithTheRoomFocused_StillSelectsTheFurnitureFirst()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var shelf_id = await context.CreateShelfAsync(furniture_id, "Estante");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        // Doble clic en la habitación: sus sub muebles pasan a ser editables.
        var room = view_model.PlanSpaces.Single(space => space.Id == room_id);
        await view_model.OpenPlanSpaceCommand.ExecuteAsync(room);
        var shelf = view_model.PlanSpaces.Single(space => space.Id == shelf_id);
        Assert.True(shelf.IsInteractive);

        var first_target = view_model.ResolvePlanClickTarget(shelf);
        Assert.Equal(furniture_id, first_target.Id);
        view_model.SelectPlanSpace(first_target);
        await view_model.RefreshPlanSelectionContentsAsync();
        Assert.Contains("Alacena", view_model.ContentTableTitle, StringComparison.Ordinal);

        Assert.Equal(shelf_id, view_model.ResolvePlanClickTarget(shelf).Id);
    }

    [Fact]
    public async Task ClickOnASibling_WithASubFurnitureSelected_SelectsTheSiblingDirectly()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var upper_id = await context.CreateShelfAsync(furniture_id, "Estante superior");
        var lower_id = await context.CreateShelfAsync(furniture_id, "Estante inferior");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        view_model.SelectPlanSpace(view_model.PlanSpaces.Single(space => space.Id == upper_id));

        var lower = view_model.PlanSpaces.Single(space => space.Id == lower_id);

        Assert.Equal(lower_id, view_model.ResolvePlanClickTarget(lower).Id);
    }

    [Fact]
    public async Task ClickOnAFurnitureWithoutSubSpaces_SelectsItDirectly()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var furniture = view_model.PlanSpaces.Single(space => space.Id == furniture_id);

        Assert.Same(furniture, view_model.ResolvePlanClickTarget(furniture));
    }

    [Fact]
    public async Task ClickOnAnEditableSpace_SelectsItDirectly()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var room = view_model.PlanSpaces.Single(space => space.Id == room_id);

        Assert.Same(room, view_model.ResolvePlanClickTarget(room));
    }
}
