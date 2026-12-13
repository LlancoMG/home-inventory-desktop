using HomeInventory.Application.Categories;
using HomeInventory.Application.Items;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// T-12.11: carga rápida sin abrir el artículo creado, mover sin saltar al
/// destino y cambio de categoría al editar conservando los campos en común.
/// </summary>
public sealed class QuickLoadDoorsCategoryTests
{
    [Fact]
    public async Task AddingSeveralItems_KeepsTheSpaceSelected_AndEachShowsItsOwnNotice()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Despensa");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        var category_id = view_model.Categories.Single(category => category.Name == "Comida").Id;

        foreach (var name in new[] { "Arroz", "Fideos" })
        {
            context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
                category_id, name, "", UnitOfMeasure.Unit, 0, room_id, 1, null, null, null));
            await view_model.AddItemCommand.ExecuteAsync();

            Assert.Null(view_model.SelectedItem);
            Assert.Equal(room_id, view_model.SelectedSpace?.Id);
            Assert.True(view_model.IsToastVisible);
            Assert.Equal($"«{name}» creado en Despensa", view_model.ToastMessage);
        }

        // El editor del siguiente artículo propone el mismo espacio.
        context.Dialogs.ItemResults.Enqueue(null);
        await view_model.AddItemCommand.ExecuteAsync();
        Assert.Equal(room_id, context.Dialogs.LastItemContext?.DefaultSpaceId);
        Assert.Equal(2, (await context.Service.ListItemsAsync()).Value!.Count);
    }

    [Fact]
    public async Task Toast_HidesByItself_AndANewOneRestartsTheTimer()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = context.ViewModel;

        var first = view_model.ShowToastAsync("Primero");
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        var second = view_model.ShowToastAsync("Segundo");
        await first;
        Assert.True(view_model.IsToastVisible);
        Assert.Equal("Segundo", view_model.ToastMessage);

        await second;
        Assert.False(view_model.IsToastVisible);
    }

    [Fact]
    public async Task EditItem_ChangesTheCategory_KeepingCommonFieldsAndDroppingTheRest()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var categories = (await context.Service.GetCategoriesAsync()).Value!;
        var clothing = categories.Single(candidate => candidate.Name == "Ropa");
        var food = categories.Single(candidate => candidate.Name == "Comida");
        var create_result = await context.Service.CreateItemAsync(new CreateItemCommand(
            clothing.Id,
            "Campera",
            "",
            UnitOfMeasure.Unit,
            0,
            room_id,
            1,
            ExtraData: new Dictionary<string, string> { ["size"] = "M", ["season"] = "Invierno" }));
        Assert.True(create_result.IsSuccess, create_result.Error?.Message);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        // El editor ya devuelve solo los campos de la nueva categoría.
        var carried = ItemExtraDataBuilder.CarryOver(
            clothing.Fields,
            new Dictionary<string, string> { ["size"] = "M", ["season"] = "Invierno" },
            food.Fields);
        context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
            food.Id, "Campera", "", UnitOfMeasure.Unit, 0, room_id, 1, null, null, null, carried));

        await view_model.EditItemCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        var detail = await context.GetItemDetailAsync(create_result.Value);
        Assert.Equal(food.Id, detail.Item.CategoryId);
        Assert.False(detail.Item.ExtraData.ContainsKey("size"));
        Assert.False(detail.Item.ExtraData.ContainsKey("season"));
    }

    [Fact]
    public async Task UpdateItem_RejectsAnUnknownCategory()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var item_id = await context.CreateItemAsync(room_id, "Taladro");

        var result = await context.Service.UpdateItemAsync(new UpdateItemCommand(
            item_id, "Taladro", "", UnitOfMeasure.Unit, 0, CategoryId: Guid.NewGuid()));

        Assert.Equal(ItemErrors.CategoryNotFound.Code, result.Error?.Code);
    }

    [Fact]
    public void CarryOver_KeepsValuesByKeyOrByVisibleName_AndDropsFieldsTheNewCategoryLacks()
    {
        var old_category_id = Guid.NewGuid();
        var new_category_id = Guid.NewGuid();
        IReadOnlyList<CategoryFieldDto> previous_fields =
        [
            Field(old_category_id, "size", "Talle"),
            Field(old_category_id, "color", "Color"),
            Field(old_category_id, "season", "Temporada")
        ];
        IReadOnlyList<CategoryFieldDto> next_fields =
        [
            Field(new_category_id, "size", "Tamaño"),
            Field(new_category_id, "tone", "color"),
            Field(new_category_id, "voltage", "Voltaje")
        ];

        var carried = ItemExtraDataBuilder.CarryOver(
            previous_fields,
            new Dictionary<string, string> { ["size"] = "L", ["color"] = "Rojo", ["season"] = "Verano" },
            next_fields);

        Assert.Equal(2, carried.Count);
        Assert.Equal("L", carried["size"]);
        Assert.Equal("Rojo", carried["tone"]);
        Assert.False(carried.ContainsKey("season"));
        Assert.False(carried.ContainsKey("voltage"));
    }

    [Fact]
    public async Task MovePicker_GoesFromBigToSmall_AndCanLeaveTheItemInASpaceWithSubspaces()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa", position_x: 400);
        var cupboard_id = await context.CreateFurnitureAsync(pantry_id, "Alacena");
        var shelf_id = await context.CreateShelfAsync(cupboard_id, "Estante alto");
        var item_id = await context.CreateItemAsync(kitchen_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        // Primer nivel: las habitaciones; la cocina (sin subespacios) no abre más niveles.
        var rooms = Assert.Single(view_model.MovePicker.Steps);
        Assert.Equal(["Cocina", "Despensa"], rooms.Options.Select(option => option.Label.Split(' ')[0]));
        Assert.Equal(kitchen_id, rooms.Selected?.SpaceId);

        // Elegir la despensa abre «Dentro de «Despensa»» con «Dejar en «Despensa»» elegido.
        rooms.Selected = rooms.Options.Single(option => option.SpaceId == pantry_id);
        var inside_pantry = view_model.MovePicker.Steps[1];
        Assert.True(inside_pantry.Selected?.IsStayHere);
        Assert.Equal(pantry_id, view_model.MoveTargetSpace?.Id);

        // Bajar hasta el estante y volver a «Dejar en «Alacena»».
        inside_pantry.Selected = inside_pantry.Options.Single(option => option.SpaceId == cupboard_id);
        var inside_cupboard = view_model.MovePicker.Steps[2];
        inside_cupboard.Selected = inside_cupboard.Options.Single(option => option.SpaceId == shelf_id);
        Assert.Equal(shelf_id, view_model.MoveTargetSpace?.Id);
        inside_cupboard.Selected = inside_cupboard.Options.Single(option => option.IsStayHere);
        Assert.Equal(cupboard_id, view_model.MoveTargetSpace?.Id);

        context.Dialogs.Confirmations.Enqueue(true);
        await view_model.MoveItemCommand.ExecuteAsync();

        var detail = await context.GetItemDetailAsync(item_id);
        Assert.All(detail.StockLots.Where(lot => lot.Status == "Active"), lot => Assert.Equal(cupboard_id, lot.SpaceId));
        // Después de mover, el selector muestra el camino completo hasta el mueble.
        Assert.Equal([pantry_id, cupboard_id], view_model.MovePicker.Steps.Take(2).Select(step => step.Selected?.SpaceId));
    }

    [Fact]
    public async Task ItemsPanel_FiltersBySpace_IncludingWhatIsInsideIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var garage_id = await context.CreateRoomAsync(home_id, "Garage", position_x: 400);
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        await context.CreateItemAsync(kitchen_id, "Sal");
        await context.CreateItemAsync(cupboard_id, "Arroz");
        await context.CreateItemAsync(garage_id, "Taladro");

        var view_model = new ItemsBrowserViewModel(context.Service);
        await view_model.InitializeAsync();
        var first_step = Assert.Single(view_model.SpaceFilter.Steps);
        Assert.Equal("Todos los espacios", first_step.Selected?.Label);
        Assert.Equal(3, view_model.Rows.Count);

        first_step.Selected = first_step.Options.Single(option => option.SpaceId == kitchen_id);
        Assert.Equal(["Arroz", "Sal"], view_model.Rows.Select(row => row.Name));
        var inside_kitchen = view_model.SpaceFilter.Steps[1];
        Assert.Equal("Todo «Cocina»", inside_kitchen.Selected?.Label);

        inside_kitchen.Selected = inside_kitchen.Options.Single(option => option.SpaceId == cupboard_id);
        Assert.Equal(["Arroz"], view_model.Rows.Select(row => row.Name));

        view_model.ClearFiltersCommand.Execute(null);
        Assert.Single(view_model.SpaceFilter.Steps);
        Assert.Equal(3, view_model.Rows.Count);
    }

    private static CategoryFieldDto Field(Guid category_id, string key, string label) =>
        new(Guid.NewGuid(), category_id, key, label, CategoryFieldDataType.Text, false, [], 0);
}
