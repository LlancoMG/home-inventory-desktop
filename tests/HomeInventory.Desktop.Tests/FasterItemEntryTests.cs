using HomeInventory.Application.Items;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Items;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// T-12.11: «Guardar y agregar otro», valores recordados, sumar al artículo
/// existente en vez de duplicarlo y carga rápida desde la tabla de contenido.
/// </summary>
public sealed class FasterItemEntryTests
{
    [Fact]
    public async Task SaveAndAddAnother_ReopensTheEditorWithTheLastCategoryUnitAndSpace()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id, "Cocina");
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa", position_x: 400);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var food_id = view_model.Categories.Single(category => category.Name == "Comida").Id;

        context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
            food_id, "Arroz", "", UnitOfMeasure.Kilogram, 0, pantry_id, 1, null, null, null, AddAnother: true));
        context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
            food_id, "Fideos", "", UnitOfMeasure.Kilogram, 0, pantry_id, 2, null, null, null));

        await view_model.AddItemCommand.ExecuteAsync();

        // El segundo editor se abrió con lo último usado.
        var second_context = context.Dialogs.LastItemContext!;
        Assert.Equal(food_id, second_context.DefaultCategoryId);
        Assert.Equal(UnitOfMeasure.Kilogram, second_context.DefaultUnit);
        Assert.Equal(pantry_id, second_context.DefaultSpaceId);
        Assert.Contains(second_context.KnownItems!, item => item.Name == "Arroz");
        Assert.Equal(["Arroz", "Fideos"], (await context.Service.ListItemsAsync()).Value!.Select(item => item.Name));
        Assert.Null(view_model.SelectedItem);

        // Un alta nueva más tarde también recuerda la categoría y la unidad.
        context.Dialogs.ItemResults.Enqueue(null);
        await view_model.AddItemCommand.ExecuteAsync();
        Assert.Equal(food_id, context.Dialogs.LastItemContext!.DefaultCategoryId);
        Assert.Equal(UnitOfMeasure.Kilogram, context.Dialogs.LastItemContext.DefaultUnit);
    }

    [Fact]
    public async Task AddingAnExistingName_OffersToAddStockInsteadOfDuplicating()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var item_id = await context.CreateItemAsync(kitchen_id, "Azúcar", quantity: 2);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var food_id = view_model.Categories.Single(category => category.Name == "Comida").Id;

        context.Dialogs.Confirmations.Enqueue(true);
        context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
            food_id, "azucar", "", UnitOfMeasure.Unit, 0, kitchen_id, 3, null, null, null));
        await view_model.AddItemCommand.ExecuteAsync();

        var only = Assert.Single((await context.Service.ListItemsAsync()).Value!);
        Assert.Equal(item_id, only.ItemId);
        Assert.Equal(5, only.TotalQuantity);
        Assert.StartsWith("Sumado a «Azúcar»", view_model.ToastMessage, StringComparison.Ordinal);

        // Si se elige no sumar, se crea otro artículo con ese nombre.
        context.Dialogs.Confirmations.Enqueue(false);
        context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
            food_id, "Azúcar", "", UnitOfMeasure.Unit, 0, kitchen_id, 1, null, null, null));
        await view_model.AddItemCommand.ExecuteAsync();
        Assert.Equal(2, (await context.Service.ListItemsAsync()).Value!.Count);
    }

    [Fact]
    public async Task QuickAdd_SavesInTheTableSpace_AndClearsTheFieldsForTheNextOne()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(pantry_id);
        await view_model.RefreshContentRowsAsync(pantry_id);

        Assert.True(view_model.CanQuickAdd);
        Assert.Equal("Agregar a «Despensa»", view_model.QuickAddHint);
        Assert.False(view_model.QuickAddCommand.CanExecute(null));

        var completed = 0;
        view_model.QuickAddCompleted += (_, _) => completed++;
        view_model.QuickAddCategory = view_model.Categories.Single(category => category.Name == "Comida");
        view_model.QuickAddName = "Leche";
        view_model.QuickAddQuantityText = "6";
        view_model.QuickAddExpiryDate = new DateTime(2027, 1, 20);
        Assert.True(view_model.QuickAddCommand.CanExecute(null));

        await view_model.QuickAddCommand.ExecuteAsync();

        var created = Assert.Single((await context.Service.ListItemsAsync()).Value!);
        Assert.Equal("Leche", created.Name);
        Assert.Equal(6, created.TotalQuantity);
        Assert.Equal(new DateOnly(2027, 1, 20), created.NearestExpiry);
        Assert.Equal("Comida", created.CategoryName);
        Assert.Contains(view_model.ContentRows, row => row.Name == "Leche");
        Assert.Equal(string.Empty, view_model.QuickAddName);
        Assert.Equal("1", view_model.QuickAddQuantityText);
        Assert.Null(view_model.QuickAddExpiryDate);
        Assert.Equal(1, completed);
        Assert.Equal("«Leche» creado en Despensa", view_model.ToastMessage);
    }

    [Fact]
    public async Task QuickAdd_RejectsAnInvalidQuantity()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(pantry_id);
        await view_model.RefreshContentRowsAsync(pantry_id);

        view_model.QuickAddName = "Leche";
        view_model.QuickAddQuantityText = "cero";
        await view_model.QuickAddCommand.ExecuteAsync();

        Assert.Single(context.Dialogs.Errors);
        Assert.Empty((await context.Service.ListItemsAsync()).Value!);
        Assert.Equal("Leche", view_model.QuickAddName);
    }

    [Fact]
    public void NameSuggestions_IgnoreAccentsAndCase_AndPutPrefixMatchesFirst()
    {
        IReadOnlyList<ItemListRowDto> known =
        [
            Row("Pan rallado"),
            Row("Azúcar negra"),
            Row("Azúcar"),
            Row("Leche")
        ];

        var matches = ItemNameSuggestions.Find(known, "  AZUCAR ");
        Assert.Equal(["Azúcar", "Azúcar negra"], matches.Similar.Select(item => item.Name));
        Assert.Equal("Azúcar", matches.Exact?.Name);

        var contains = ItemNameSuggestions.Find(known, "rall");
        Assert.Equal("Pan rallado", Assert.Single(contains.Similar).Name);
        Assert.Null(contains.Exact);

        Assert.Empty(ItemNameSuggestions.Find(known, "a").Similar);
    }

    private static ItemListRowDto Row(string name) =>
        new(Guid.NewGuid(), name, Guid.NewGuid(), "Comida", "Casa › Cocina", 1, UnitOfMeasure.Unit, 0, null, false, false, false);
}
