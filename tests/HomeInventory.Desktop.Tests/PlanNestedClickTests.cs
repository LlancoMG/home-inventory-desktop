using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Clic sobre un sub mueble en el plano 2D: el primer clic selecciona el
/// espacio editable que lo contiene y muestra su contenido; los siguientes
/// bajan un nivel por vez, igual que en la vista 3D.
/// </summary>
public sealed class PlanNestedClickTests
{
    [Fact]
    public async Task ClickOnANestedSpace_SelectsItsContainerFirst_AndThenGoesDownOneLevelPerClick()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var shelf_id = await context.CreateShelfAsync(furniture_id, "Estante");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var shelf = view_model.PlanSpaces.Single(space => space.Id == shelf_id);
        Assert.False(shelf.IsInteractive);

        var first_target = view_model.ResolvePlanClickTarget(shelf);
        Assert.Equal(room_id, first_target.Id);
        view_model.SelectPlanSpace(first_target);

        var second_target = view_model.ResolvePlanClickTarget(shelf);
        Assert.Equal(furniture_id, second_target.Id);
        view_model.SelectPlanSpace(second_target);
        await view_model.RefreshPlanSelectionContentsAsync();
        Assert.Contains("Alacena", view_model.ContentTableTitle, StringComparison.Ordinal);

        var third_target = view_model.ResolvePlanClickTarget(shelf);
        Assert.Equal(shelf_id, third_target.Id);
        view_model.SelectPlanSpace(third_target);

        // Ya en el más interno, otro clic lo mantiene.
        Assert.Equal(shelf_id, view_model.ResolvePlanClickTarget(shelf).Id);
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
