using System.IO;
using System.Windows.Media;
using HomeInventory.Application.Items;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Application.Stock;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Data;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Users;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public async Task InitializeAsync_LoadsTreeAndSelectsHome()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;

        await view_model.InitializeAsync();

        Assert.Single(view_model.SpaceTree);
        Assert.Equal(home_id, view_model.SpaceTree[0].Id);
        Assert.Single(view_model.SpaceTree[0].Children);
        Assert.Equal(room_id, view_model.SpaceTree[0].Children[0].Id);
        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.NotEmpty(view_model.Categories);
        Assert.Single(view_model.PlanSpaces);
        Assert.Single(view_model.Breadcrumbs);
        Assert.True(view_model.Breadcrumbs[0].IsCurrent);
        Assert.Equal("Subespacios de Casa", view_model.PlanLevelLabel);
        Assert.True(view_model.HasPlanLevel);
        Assert.True(view_model.HasSelectedSpace);
        Assert.False(view_model.HasSelectedItem);
        Assert.False(view_model.IsDetailEmpty);
        Assert.Contains("Datos cargados", view_model.StatusMessage);
        Assert.Contains("espacio(s)", view_model.SpaceCountLabel);
        Assert.Equal(context.Database.DatabasePath, view_model.DatabasePathLabel);
        Assert.False(view_model.DeleteSpaceCommand.CanExecute(null));
    }

    [Fact]
    public async Task SelectingPlanSpace_DoesNotRaisePlanLevelChanged()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Dormitorio");
        await context.CreateFurnitureAsync(room_id, "Armario");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);

        var notifications = 0;
        view_model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.PlanLevelLabel))
            {
                notifications++;
            }
        };

        view_model.SelectPlanSpace(view_model.PlanSpaces.Single());

        Assert.Equal(0, notifications);
    }

    [Fact]
    public async Task SelectSpaceAsync_LoadsLotsBreadcrumbsAndPlan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var item_id = await context.CreateItemAsync(furniture_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var room_node = view_model.SpaceTree[0].Children.Single();
        await view_model.SelectSpaceAsync(room_node);

        Assert.Equal(room_id, view_model.SelectedSpace?.Id);
        Assert.Equal(2, view_model.Breadcrumbs.Count);
        Assert.Equal("Casa", view_model.Breadcrumbs[0].Name);
        Assert.False(view_model.Breadcrumbs[0].IsCurrent);
        Assert.Equal("Cocina", view_model.Breadcrumbs[1].Name);
        Assert.True(view_model.Breadcrumbs[1].IsCurrent);
        Assert.Single(view_model.PlanSpaces);
        Assert.Equal(furniture_id, view_model.PlanSpaces[0].Id);
        Assert.Equal("Subespacios de Cocina", view_model.PlanLevelLabel);
        Assert.Equal("150 × 60 cm", view_model.PlanSpaces[0].SizeLabel);
        Assert.False(view_model.PlanSpaces[0].ShowDetails);
        Assert.Empty(view_model.SpaceLots);
        Assert.True(view_model.GoUpCommand.CanExecute(null));
        Assert.True(view_model.DeleteSpaceCommand.CanExecute(null));

        var furniture_node = room_node.Children.Single();
        await view_model.SelectSpaceAsync(furniture_node);

        Assert.Equal(furniture_id, view_model.SelectedSpace?.Id);
        Assert.Single(view_model.SpaceLots);
        Assert.Equal("Arroz", view_model.SpaceLots[0].ItemName);
        Assert.Equal(item_id, view_model.SpaceLots[0].ItemId);
        Assert.Equal(2m, view_model.SpaceLots[0].Quantity);
        Assert.NotNull(view_model.SelectedSpaceLot);
        Assert.True(view_model.OpenSpaceLotItemCommand.CanExecute(null));

        await view_model.GoUpCommand.ExecuteAsync();

        Assert.Equal(room_id, view_model.SelectedSpace?.Id);
    }

    [Fact]
    public async Task GoUpCommand_IsDisabledAtHomeAndReturnsToTheParent()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        Assert.False(view_model.GoUpCommand.CanExecute(null));

        await view_model.SelectSpaceByIdAsync(room_id);

        Assert.True(view_model.GoUpCommand.CanExecute(null));

        await view_model.GoUpCommand.ExecuteAsync();

        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Single(view_model.Breadcrumbs);
        Assert.True(view_model.Breadcrumbs[0].IsCurrent);
        Assert.Equal(room_id, Assert.Single(view_model.PlanSpaces).Id);
        Assert.False(view_model.GoUpCommand.CanExecute(null));
    }

    [Fact]
    public async Task Breadcrumbs_MarkOnlyTheLastLevelAsCurrent()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(furniture_id);

        Assert.Equal(3, view_model.Breadcrumbs.Count);
        Assert.Equal("Casa", view_model.Breadcrumbs[0].Name);
        Assert.Equal("Cocina", view_model.Breadcrumbs[1].Name);
        Assert.Equal("Alacena", view_model.Breadcrumbs[2].Name);
        Assert.False(view_model.Breadcrumbs[0].IsCurrent);
        Assert.False(view_model.Breadcrumbs[1].IsCurrent);
        Assert.True(view_model.Breadcrumbs[2].IsCurrent);
    }

    [Fact]
    public async Task NavigateBreadcrumbCommand_GoesBackToTheSelectedAncestor()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(furniture_id);

        var room_crumb = view_model.Breadcrumbs.Single(breadcrumb => breadcrumb.Id == room_id);
        await view_model.NavigateBreadcrumbCommand.ExecuteAsync(room_crumb);

        Assert.Equal(room_id, view_model.SelectedSpace?.Id);
        Assert.Equal(2, view_model.Breadcrumbs.Count);
        Assert.True(view_model.Breadcrumbs[^1].IsCurrent);
        Assert.Equal(furniture_id, Assert.Single(view_model.PlanSpaces).Id);

        await view_model.NavigateBreadcrumbCommand.ExecuteAsync(view_model.Breadcrumbs[0]);

        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Single(view_model.Breadcrumbs);
        Assert.True(view_model.Breadcrumbs[0].IsCurrent);
        // En la vista general se ve el espacio hijo y, dentro, el espacio anidado.
        Assert.Contains(view_model.PlanSpaces, space => space.Id == room_id && !space.IsNested);
        Assert.Contains(view_model.PlanSpaces, space => space.Id == furniture_id && space.IsNested);
        Assert.False(view_model.GoUpCommand.CanExecute(null));
    }

    [Fact]
    public async Task OpenPlanSpaceCommand_FocusesTheSpaceWithoutRebuildingThePlan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        // La vista general del hogar muestra la habitación y, dentro, el mueble.
        Assert.Equal(2, view_model.PlanSpaces.Count);
        var room_plan = view_model.PlanSpaces.Single(space => space.Id == room_id && !space.IsNested);
        Assert.True(view_model.PlanSpaces.Single(space => space.Id == furniture_id).IsNested);
        view_model.SelectPlanSpace(room_plan);
        Assert.True(room_plan.IsSelected);

        await view_model.OpenPlanSpaceCommand.ExecuteAsync(room_plan);

        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Same(room_plan, view_model.SelectedPlanSpace);
        Assert.True(room_plan.IsSelected);
        Assert.Single(view_model.Breadcrumbs);
        Assert.Equal(2, view_model.PlanSpaces.Count);
        Assert.True(room_plan.IsInteractive);
        Assert.True(view_model.PlanSpaces.Single(space => space.Id == furniture_id).IsInteractive);
    }

    [Fact]
    public async Task OpenPlanSpaceCommand_SwitchesFocusBetweenSpacesWithADoubleClick()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var bedroom_id = await context.CreateRoomAsync(home_id, "Dormitorio");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var wardrobe_id = await context.CreateFurnitureAsync(bedroom_id, "Placard");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var kitchen = view_model.PlanSpaces.Single(space => space.Id == kitchen_id);
        var bedroom = view_model.PlanSpaces.Single(space => space.Id == bedroom_id);
        var cupboard = view_model.PlanSpaces.Single(space => space.Id == cupboard_id);
        var wardrobe = view_model.PlanSpaces.Single(space => space.Id == wardrobe_id);

        await view_model.OpenPlanSpaceCommand.ExecuteAsync(kitchen);

        Assert.True(kitchen.IsInteractive);
        Assert.True(cupboard.IsInteractive);
        Assert.False(bedroom.IsInteractive);
        Assert.False(wardrobe.IsInteractive);

        // Un segundo doble clic sobre un mueble de otra habitación cambia el
        // enfoque a esa habitación sin salir del nivel.
        await view_model.OpenPlanSpaceCommand.ExecuteAsync(wardrobe);

        Assert.True(bedroom.IsInteractive);
        Assert.True(wardrobe.IsInteractive);
        Assert.False(kitchen.IsInteractive);
        Assert.False(cupboard.IsInteractive);
        Assert.Same(bedroom, view_model.SelectedPlanSpace);
        Assert.Contains("Enfoque en «Dormitorio»", view_model.StatusMessage);
    }

    [Fact]
    public async Task RotatePlanCommands_TurnTheWholeViewWithStepsAndWrapAround()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        Assert.Equal(0, view_model.PlanRotation);

        view_model.RotatePlanRightCommand.Execute(null);
        Assert.Equal(15, view_model.PlanRotation);
        Assert.Equal("15°", view_model.PlanRotationLabel);

        view_model.RotatePlanLeftCommand.Execute(null);
        view_model.RotatePlanLeftCommand.Execute(null);
        Assert.Equal(345, view_model.PlanRotation);

        view_model.ResetZoomCommand.Execute(null);
        Assert.Equal(0, view_model.PlanRotation);
        Assert.Equal(1.0, view_model.PlanZoom);
    }

    [Fact]
    public async Task SearchAsync_FindsItemAndSelectsDetail()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var item_id = await context.CreateItemAsync(
            room_id,
            "Arroz integral",
            quantity: 2.5m,
            unit: UnitOfMeasure.Kilogram);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        view_model.SearchText = "Arroz";
        await (view_model.PendingSearchTask ?? Task.CompletedTask);

        Assert.Single(view_model.SearchResults);
        Assert.True(view_model.IsSearchOpen);
        Assert.True(view_model.HasSearchResults);
        Assert.Contains("coincidencia", view_model.StatusMessage);

        var search_result = view_model.SearchResults[0];
        Assert.Equal(item_id, search_result.ItemId);
        Assert.Contains("Casa › Cocina", search_result.LocationPath);

        await view_model.SelectSearchResultAsync(search_result);

        Assert.NotNull(view_model.SelectedItem);
        Assert.Equal("Arroz integral", view_model.SelectedItem!.Name);
        Assert.Equal(2.5m, view_model.SelectedItem.TotalQuantity);
        Assert.True(view_model.HasSelectedItem);
        Assert.False(view_model.HasSelectedSpace);
        Assert.False(view_model.IsDetailEmpty);
        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Equal(room_id, Assert.Single(view_model.PlanSpaces, plan_space => plan_space.IsSearchResult).Id);
        Assert.Contains("Casa › Cocina", view_model.SelectedItem.LocationPath);
        Assert.Null(view_model.ItemPhoto);
        Assert.False(view_model.HasItemPhoto);
        Assert.False(view_model.IsSearchOpen);
        Assert.Equal(room_id, view_model.MoveTargetSpace?.Id);

        view_model.ClearSearch();

        Assert.Equal(string.Empty, view_model.SearchText);
        Assert.Empty(view_model.SearchResults);
        Assert.False(view_model.IsSearchOpen);
        Assert.True(view_model.IsSearchTextEmpty);
        Assert.All(view_model.PlanSpaces, plan_space => Assert.False(plan_space.IsSearchResult));
    }

    [Fact]
    public async Task SelectSearchResultAsync_HighlightsTheContainerSpaceInThePlan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var other_id = await context.CreateFurnitureAsync(kitchen_id, "Vitrina");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        await view_model.SelectSearchResultAsync(new SearchResultDto(
            item_id,
            "Arroz",
            "Comida",
            "Casa › Cocina › Alacena",
            2m,
            UnitOfMeasure.Unit));

        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.NotNull(view_model.SelectedItem);
        var highlighted = Assert.Single(view_model.PlanSpaces, plan_space => plan_space.IsSearchResult);
        Assert.Equal(cupboard_id, highlighted.Id);
        Assert.DoesNotContain(
            view_model.PlanSpaces,
            plan_space => plan_space.Id == other_id && plan_space.IsSearchResult);
    }

    [Fact]
    public async Task SelectSearchResultAsync_StopsAtTheFurnitureWithoutOpeningItsInterior()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var shelf_id = await context.CreateShelfAsync(cupboard_id);
        var box_id = await context.CreateBoxAsync(shelf_id);
        var item_id = await context.CreateItemAsync(
            box_id,
            "Yerba mate Lucchetti",
            quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        await view_model.SelectSearchResultAsync(new SearchResultDto(
            item_id,
            "Yerba mate Lucchetti",
            "Comida",
            "Casa › Cocina › Alacena › Estante superior › Caja de herramientas",
            1m,
            UnitOfMeasure.Unit));

        // El artículo está en una caja dentro del estante del mueble: se debe
        // quedar en el plano principal de la casa resaltando el mueble completo,
        // sin entrar a mostrar el interior de la alacena.
        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        var highlighted = Assert.Single(view_model.PlanSpaces, plan_space => plan_space.IsSearchResult);
        Assert.Equal(cupboard_id, highlighted.Id);

        await view_model.OpenScene3DCommand.ExecuteAsync();

        Assert.Equal(home_id, view_model.Scene3DViewedSpaceId);
        Assert.Equal(cupboard_id, view_model.Scene3DHighlightSpaceId);
    }

    [Fact]
    public async Task SelectSearchResultAsync_ReturnsToTheMainPlan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var item_id = await context.CreateItemAsync(kitchen_id, "Arroz", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);
        Assert.Empty(view_model.PlanSpaces);

        await view_model.SelectSearchResultAsync(new SearchResultDto(
            item_id,
            "Arroz",
            "Comida",
            "Casa › Cocina",
            1m,
            UnitOfMeasure.Unit));

        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Equal(kitchen_id, Assert.Single(view_model.PlanSpaces, plan_space => plan_space.IsSearchResult).Id);
    }

    [Fact]
    public async Task SelectSearchResultAsync_IgnoresResultsWhoseItemNoLongerExists()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);

        await view_model.SelectSearchResultAsync(new SearchResultDto(
            Guid.NewGuid(),
            "Fantasma",
            "Comida",
            "Casa › Cocina",
            1m,
            UnitOfMeasure.Unit));

        Assert.Null(view_model.SelectedItem);
        Assert.Equal(kitchen_id, view_model.SelectedSpace?.Id);
        Assert.DoesNotContain(view_model.PlanSpaces, plan_space => plan_space.IsSearchResult);
    }

    [Fact]
    public async Task SelectSearchResultAsync_HighlightClearsWhenNavigating()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSearchResultAsync(new SearchResultDto(
            item_id,
            "Arroz",
            "Comida",
            "Casa › Cocina › Alacena",
            2m,
            UnitOfMeasure.Unit));
        Assert.Contains(view_model.PlanSpaces, plan_space => plan_space.IsSearchResult);

        await view_model.SelectSpaceByIdAsync(kitchen_id);

        Assert.All(view_model.PlanSpaces, plan_space => Assert.False(plan_space.IsSearchResult));
    }

    [Fact]
    public async Task AddItemCommand_CreatesItem_KeepsTheSpaceForTheNextOne_AndShowsANotice()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var category_id = view_model.Categories.Single(category => category.Name == "Comida").Id;
        context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
            category_id,
            "Café",
            "Molido",
            UnitOfMeasure.Kilogram,
            1,
            room_id,
            2.5m,
            null,
            "Marca",
            "123"));

        Assert.True(view_model.AddItemCommand.CanExecute(null));
        await view_model.AddItemCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        // T-12.11: no abre el artículo creado; avisa y deja el espacio listo para otro.
        Assert.Null(view_model.SelectedItem);
        Assert.Contains("creado", view_model.StatusMessage);
        Assert.True(view_model.IsToastVisible);
        Assert.StartsWith("«Café» creado", view_model.ToastMessage, StringComparison.Ordinal);

        var created = Assert.Single((await context.Service.ListItemsAsync()).Value!);
        Assert.Equal(2.5m, created.TotalQuantity);
        Assert.Equal(UnitOfMeasure.Kilogram, created.Unit);
        var detail = await context.GetItemDetailAsync(created.ItemId);
        Assert.Equal("123", detail.Item.Barcode);
        Assert.Equal("Café", detail.Item.Name);
        Assert.Equal("Marca", detail.Item.Brand);
    }

    [Fact]
    public async Task AddItemCommand_SavesCategoryExtraData()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var category_id = view_model.Categories.Single(category => category.Name == "Ropa").Id;
        context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
            category_id,
            "Camisa",
            "Camisa de vestir",
            UnitOfMeasure.Unit,
            0,
            room_id,
            1,
            null,
            null,
            null,
            new Dictionary<string, string>
            {
                ["size"] = "M",
                ["season"] = "Invierno"
            }));

        await view_model.AddItemCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        var detail = await context.GetItemDetailAsync(Assert.Single((await context.Service.ListItemsAsync()).Value!).ItemId);
        Assert.Equal("M", detail.Item.ExtraData["size"]);
        Assert.Equal("Invierno", detail.Item.ExtraData["season"]);
    }

    [Fact]
    public async Task EditItemCommand_UpdatesCategoryExtraData()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var categories = await context.Service.GetCategoriesAsync();
        Assert.True(categories.IsSuccess, categories.Error?.Message);
        var category = categories.Value!.Single(candidate => candidate.Name == "Ropa");
        var create_result = await context.Service.CreateItemAsync(new CreateItemCommand(
            category.Id,
            "Camisa",
            "Camisa de vestir",
            UnitOfMeasure.Unit,
            0,
            room_id,
            1,
            ExtraData: new Dictionary<string, string> { ["size"] = "S", ["season"] = "Verano" }));
        Assert.True(create_result.IsSuccess, create_result.Error?.Message);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
            category.Id,
            "Camisa nueva",
            "Camisa de vestir",
            UnitOfMeasure.Unit,
            0,
            room_id,
            1,
            null,
            null,
            null,
            new Dictionary<string, string> { ["size"] = "M", ["season"] = "Invierno" }));

        await view_model.EditItemCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        Assert.Equal("Camisa nueva", view_model.SelectedItem!.Name);
        var detail = await context.GetItemDetailAsync(create_result.Value);
        Assert.Equal("M", detail.Item.ExtraData["size"]);
        Assert.Equal("Invierno", detail.Item.ExtraData["season"]);
    }

    [Fact]
    public async Task AttachPhotoFromPathAsync_AddsPhotoAndLoadsImage()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Lámpara", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        var photo_path = Path.Combine(context.DataDirectory, "lampara.png");
        using (var bitmap = new SKBitmap(100, 80))
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Orange);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            await File.WriteAllBytesAsync(photo_path, data.ToArray());
        }

        await view_model.AttachPhotoFromPathAsync(photo_path);

        Assert.Empty(context.Dialogs.Errors);
        Assert.True(view_model.HasItemPhoto);
        Assert.NotNull(view_model.ItemPhoto);
        Assert.Contains("Foto agregada", view_model.StatusMessage);
    }

    [Fact]
    public async Task StockCommands_AddRemoveAndAdjust()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Leche", quantity: 3);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        Assert.Equal(3m, view_model.SelectedItem!.TotalQuantity);

        view_model.StockQuantityText = "2";
        await view_model.AddStockCommand.ExecuteAsync();
        Assert.Equal(5m, view_model.SelectedItem!.TotalQuantity);

        view_model.StockQuantityText = "1";
        await view_model.RemoveStockCommand.ExecuteAsync();
        Assert.Equal(4m, view_model.SelectedItem!.TotalQuantity);

        view_model.StockQuantityText = "6";
        await view_model.AdjustStockCommand.ExecuteAsync();
        Assert.Equal(6m, view_model.SelectedItem!.TotalQuantity);
        Assert.Equal(6m, view_model.SelectedItemLot!.Quantity);
        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task AddSpaceCommand_CreatesChildSpaceWithoutEnteringIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Room,
            "Baño",
            "Baño principal",
            "#4466AA",
            300,
            250,
            300,
            0,
            0,
            home_id));

        await view_model.AddSpaceCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        Assert.Single(view_model.SpaceTree[0].Children);
        Assert.Equal("Baño", view_model.SpaceTree[0].Children[0].Name);

        // Crear la habitación no cambia el nivel: se sigue viendo la casa y el
        // nuevo espacio queda seleccionado en el plano.
        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Single(view_model.Breadcrumbs);
        var created = Assert.Single(view_model.PlanSpaces);
        Assert.Equal("Baño", created.Name);
        Assert.True(created.IsSelected);
        Assert.Contains("creado", view_model.StatusMessage);
    }

    [Fact]
    public async Task DetailCommands_AddChildSpaceAndItemToTheSelectedPlanSpace()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        view_model.SelectPlanSpace(view_model.PlanSpaces.Single());
        await view_model.RefreshPlanSelectionContentsAsync();

        Assert.Equal(room_id, view_model.SelectedDetailSpace?.Id);
        Assert.True(view_model.AddDetailSpaceCommand.CanExecute(null));
        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Furniture,
            "Alacena",
            "",
            "#886644",
            150,
            200,
            60,
            10,
            20,
            room_id));

        await view_model.AddDetailSpaceCommand.ExecuteAsync();

        var furniture = view_model.PlanSpaces.Single(space => space.Name == "Alacena");
        Assert.Equal("Alacena", furniture.Name);
        Assert.Equal(room_id, furniture.ParentId);
        Assert.Equal(furniture.Id, view_model.SelectedDetailSpace?.Id);

        var category_id = view_model.Categories.Single(category => category.Name == "Comida").Id;
        context.Dialogs.ItemResults.Enqueue(new ItemEditorResult(
            category_id,
            "Café",
            "",
            UnitOfMeasure.Kilogram,
            0,
            furniture.Id,
            1,
            null,
            "",
            ""));

        Assert.True(view_model.AddDetailItemCommand.CanExecute(null));
        await view_model.AddDetailItemCommand.ExecuteAsync();

        // T-12.11: el mueble sigue elegido para seguir cargando; el artículo no se abre.
        Assert.Null(view_model.SelectedItem);
        var created = Assert.Single((await context.Service.ListItemsAsync()).Value!);
        Assert.Equal("Café", created.Name);
        Assert.Contains("Alacena", created.LocationPath);
        Assert.Equal(furniture.Id, Assert.Single((await context.GetItemDetailAsync(created.ItemId)).StockLots).SpaceId);
        Assert.Equal(furniture.Id, view_model.Scene3DSelectedSpaceId);
        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task SelectSharedSpaceAsync_FurnitureKeepsDetailActionsAvailableForThe3DInspector()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.SelectSharedSpaceAsync(furniture_id);

        Assert.Equal(furniture_id, view_model.SelectedDetailSpace?.Id);
        Assert.True(view_model.ShowSelectedSpaceDetails);
        Assert.True(view_model.EditDetailSpaceCommand.CanExecute(null));
        Assert.True(view_model.AddDetailSpaceCommand.CanExecute(null));
        Assert.True(view_model.AddDetailItemCommand.CanExecute(null));
        Assert.True(view_model.DeleteDetailSpaceCommand.CanExecute(null));

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Shelf,
            "Estante superior",
            "",
            "#448866",
            80,
            40,
            30,
            0,
            0,
            furniture_id));

        await view_model.AddDetailSpaceCommand.ExecuteAsync();

        var shelf = Assert.Single(view_model.PlanSpaces, space => space.Name == "Estante superior");
        Assert.Equal(furniture_id, shelf.ParentId);
        Assert.Equal(shelf.Id, view_model.SelectedDetailSpace?.Id);
        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task EditSpaceCommand_UpdatesDetailsAndMovesSpace()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa", position_x: 400);
        var furniture_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(furniture_id);

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Furniture,
            "Alacena renovada",
            "Con puertas nuevas",
            "#123456",
            180,
            210,
            70,
            10,
            20,
            pantry_id));

        await view_model.EditSpaceCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        var space_context = context.Dialogs.LastSpaceContext;
        Assert.NotNull(space_context);
        Assert.True(space_context!.IsEdit);
        Assert.Equal(furniture_id, space_context.ExistingSpace?.Id);
        Assert.Contains(space_context.MoveTargets!, option => option.Id == pantry_id);
        Assert.DoesNotContain(space_context.MoveTargets!, option => option.Id == furniture_id);

        Assert.Equal("Alacena renovada", view_model.SelectedSpace?.Name);
        Assert.Equal(pantry_id, view_model.SelectedSpace?.ParentId);
        Assert.Equal("Despensa", view_model.Breadcrumbs[^2].Name);
        Assert.Equal("Alacena renovada", view_model.Breadcrumbs[^1].Name);
        Assert.Contains("movido", view_model.StatusMessage);

        var pantry_contents = await context.Service.GetSpaceContentsAsync(pantry_id);
        Assert.True(pantry_contents.IsSuccess, pantry_contents.Error?.Message);
        var moved_space = Assert.Single(pantry_contents.Value!.ChildSpaces);
        Assert.Equal(furniture_id, moved_space.Id);
        Assert.Equal("Alacena renovada", moved_space.Name);
        Assert.Equal("#123456", moved_space.Color);
        Assert.Equal(180, moved_space.Width);
        Assert.Equal(210, moved_space.Height);
        Assert.Equal(70, moved_space.Depth);
        Assert.Equal(10, moved_space.PositionX);
        Assert.Equal(20, moved_space.PositionZ);
    }

    [Fact]
    public async Task EditSpaceCommand_ReparentKeepsPositionInsideNewParent()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa", position_x: 400);
        var furniture_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(furniture_id);

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Furniture,
            "Alacena",
            string.Empty,
            "#123456",
            180,
            210,
            70,
            900,
            900,
            pantry_id));

        await view_model.EditSpaceCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        var pantry_contents = await context.Service.GetSpaceContentsAsync(pantry_id);
        Assert.True(pantry_contents.IsSuccess, pantry_contents.Error?.Message);
        var moved_space = Assert.Single(pantry_contents.Value!.ChildSpaces);
        Assert.Equal(220, moved_space.PositionX);
        Assert.Equal(330, moved_space.PositionZ);
    }

    [Fact]
    public async Task EditSpaceCommand_AutoPlaceMovesToFreeSpot()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateFurnitureAsync(room_id, "Alacena");
        var moving_result = await context.Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Furniture,
            "Mesita",
            room_id,
            Width: 150,
            Height: 60,
            Depth: 60,
            PositionX: 900,
            PositionZ: 900,
            Color: "#886644"));
        Assert.True(moving_result.IsSuccess, moving_result.Error?.Message);
        var moving_id = moving_result.Value;

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(moving_id);

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Furniture,
            "Mesita",
            string.Empty,
            "#886644",
            150,
            60,
            60,
            900,
            900,
            room_id,
            PlaceAutomatically: true));

        await view_model.EditSpaceCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        var room_contents = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.True(room_contents.IsSuccess, room_contents.Error?.Message);
        var moved = Assert.Single(room_contents.Value!.ChildSpaces, space => space.Id == moving_id);
        var other = Assert.Single(room_contents.Value.ChildSpaces, space => space.Id != moving_id);
        Assert.False(
            moved.PositionX < other.PositionX + other.Width
            && moved.PositionX + moved.Width > other.PositionX
            && moved.PositionZ < other.PositionZ + other.Depth
            && moved.PositionZ + moved.Depth > other.PositionZ);
    }

    [Fact]
    public async Task EditSpaceCommand_UpdatesHomeDetailsWithoutMoving()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Home,
            "Casa renovada",
            "DescripciÃ³n nueva",
            "#ABCDEF",
            1200,
            320,
            900,
            5,
            15,
            null));

        await view_model.EditSpaceCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        Assert.NotNull(context.Dialogs.LastSpaceContext);
        Assert.Empty(context.Dialogs.LastSpaceContext!.MoveTargets!);
        Assert.Equal("Casa renovada", view_model.SelectedSpace?.Name);
        Assert.Null(view_model.SelectedSpace?.ParentId);
        Assert.Contains("actualizado", view_model.StatusMessage);
        Assert.DoesNotContain("movido", view_model.StatusMessage);

        var contents = await context.Service.GetSpaceContentsAsync(home_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        Assert.Equal("Casa renovada", contents.Value!.Space.Name);
        Assert.Equal("#ABCDEF", contents.Value.Space.Color);
        Assert.Equal(1200, contents.Value.Space.Width);
        Assert.Equal(320, contents.Value.Space.Height);
        Assert.Equal(900, contents.Value.Space.Depth);
        Assert.Equal(5, contents.Value.Space.PositionX);
        Assert.Equal(15, contents.Value.Space.PositionZ);
    }
    [Fact]
    public async Task EditSpaceCommand_ShowsErrorWhenUpdateFails()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var original_name = view_model.SelectedSpace?.Name;

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Home,
            "Casa inválida",
            string.Empty,
            "#ABCDEF",
            0,
            100,
            100,
            0,
            0,
            null));

        await view_model.EditSpaceCommand.ExecuteAsync();

        Assert.Single(context.Dialogs.Errors);
        Assert.Equal(original_name, view_model.SelectedSpace?.Name);
        Assert.Equal(context.Dialogs.Errors[0], view_model.StatusMessage);

        var contents = await context.Service.GetSpaceContentsAsync(home_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        Assert.Equal(original_name, contents.Value!.Space.Name);
    }

    [Fact]
    public async Task DeleteItemCommand_RemovesItemWithoutStock()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Pan", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        view_model.StockQuantityText = "1";
        await view_model.RemoveStockCommand.ExecuteAsync();

        context.Dialogs.Confirmations.Enqueue(true);
        await view_model.DeleteItemCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        Assert.Null(view_model.SelectedItem);
        Assert.Empty(view_model.SpaceLots);

        var search = await context.Service.SearchAsync("Pan");
        Assert.True(search.IsSuccess, search.Error?.Message);
        Assert.Empty(search.Value!.Results);
    }

    [Fact]
    public async Task DeleteItemCommand_WithStock_DeletesLotsAfterConfirmation()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Arroz", quantity: 4);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        context.Dialogs.Confirmations.Enqueue(true);
        await view_model.DeleteItemCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        Assert.Null(view_model.SelectedItem);
        Assert.Empty(view_model.SpaceLots);
        Assert.Contains("eliminado", view_model.StatusMessage);
    }

    [Fact]
    public async Task DeleteItemCommand_WithStockCancelled_KeepsItem()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Arroz", quantity: 4);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        context.Dialogs.Confirmations.Enqueue(false);
        await view_model.DeleteItemCommand.ExecuteAsync();

        Assert.NotNull(view_model.SelectedItem);
        Assert.Equal(4m, view_model.SelectedItem!.TotalQuantity);
        Assert.Single(view_model.SpaceLots);
    }

    [Fact]
    public async Task RemoveOneFromLotCommand_ItemLot_RemovesOneUnit()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Leche", quantity: 3);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        var lot = view_model.SelectedItem!.Lots.Single();
        Assert.True(view_model.RemoveOneFromLotCommand.CanExecute(lot));
        await view_model.RemoveOneFromLotCommand.ExecuteAsync(lot);

        Assert.Empty(context.Dialogs.Errors);
        Assert.Equal(2m, view_model.SelectedItem!.TotalQuantity);
        Assert.Contains("Se quitó 1", view_model.StatusMessage);
    }

    [Fact]
    public async Task RemoveOneFromLotCommand_LastUnit_HidesLot()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Leche", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        await view_model.RemoveOneFromLotCommand.ExecuteAsync(view_model.SelectedItem!.Lots.Single());

        Assert.Empty(view_model.SelectedItem!.Lots);
        Assert.Equal("Sin stock", view_model.SelectedItem.StatusLabel);
    }

    [Fact]
    public async Task DeleteLotCommand_ItemLotConfirmed_DeletesLot()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Leche", quantity: 5);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        context.Dialogs.Confirmations.Enqueue(true);
        await view_model.DeleteLotCommand.ExecuteAsync(view_model.SelectedItem!.Lots.Single());

        Assert.Empty(context.Dialogs.Errors);
        Assert.Empty(view_model.SelectedItem!.Lots);
        Assert.Equal(0m, view_model.SelectedItem.TotalQuantity);
        Assert.Empty(view_model.SpaceLots);
        Assert.Contains("Se eliminó", view_model.StatusMessage);

        // El artículo queda sin stock y ya se puede eliminar sin vaciar lotes.
        context.Dialogs.Confirmations.Enqueue(true);
        await view_model.DeleteItemCommand.ExecuteAsync();
        Assert.Empty(context.Dialogs.Errors);
        Assert.Null(view_model.SelectedItem);
    }

    [Fact]
    public async Task DeleteLotCommand_Cancelled_KeepsLot()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Leche", quantity: 5);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        context.Dialogs.Confirmations.Enqueue(false);
        await view_model.DeleteLotCommand.ExecuteAsync(view_model.SelectedItem!.Lots.Single());

        Assert.Equal(5m, view_model.SelectedItem!.TotalQuantity);
        Assert.Single(view_model.SpaceLots);
    }

    [Fact]
    public async Task DeleteLotCommand_FromSpaceDetail_RefreshesSpaceLots()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Leche", quantity: 2);
        await context.CreateItemAsync(room_id, "Pan", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);
        Assert.Null(view_model.SelectedItem);
        Assert.Equal(2, view_model.DetailSpaceLots.Count);

        var bread_lot = view_model.DetailSpaceLots.Single(lot => lot.ItemName == "Pan");
        context.Dialogs.Confirmations.Enqueue(true);
        await view_model.DeleteLotCommand.ExecuteAsync(bread_lot);

        Assert.Empty(context.Dialogs.Errors);
        var remaining_lot = Assert.Single(view_model.DetailSpaceLots);
        Assert.Equal("Leche", remaining_lot.ItemName);
        Assert.Single(view_model.SpaceLots);
    }

    [Fact]
    public async Task RemoveOneFromLotCommand_FromSpaceDetail_UpdatesQuantity()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Leche", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);

        await view_model.RemoveOneFromLotCommand.ExecuteAsync(view_model.DetailSpaceLots.Single());

        Assert.Empty(context.Dialogs.Errors);
        Assert.Equal(1m, view_model.DetailSpaceLots.Single().Quantity);
    }

    [Fact]
    public async Task DeleteSpaceCommand_CascadesWhenSpaceHasContent()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateItemAsync(room_id, "Sartén", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        context.Dialogs.Confirmations.Enqueue(true);
        context.Dialogs.Confirmations.Enqueue(true);
        await view_model.DeleteSpaceCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        Assert.Empty(view_model.SpaceTree[0].Children);
        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Contains("eliminado", view_model.StatusMessage);
    }

    [Fact]
    public async Task DeleteDetailSpaceCommand_DeletesTheSpaceSelectedInThePlan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateItemAsync(room_id, "Sartén", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        view_model.SelectPlanSpace(view_model.PlanSpaces.Single(space => space.Id == room_id));
        await view_model.RefreshPlanSelectionContentsAsync();

        Assert.Equal(room_id, view_model.SelectedDetailSpace?.Id);
        Assert.True(view_model.DeleteDetailSpaceCommand.CanExecute(null));
        context.Dialogs.Confirmations.Enqueue(true);
        context.Dialogs.Confirmations.Enqueue(true);

        await view_model.DeleteDetailSpaceCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        Assert.Empty(view_model.SpaceTree[0].Children);
        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Contains("eliminado", view_model.StatusMessage);
    }

    [Fact]
    public async Task SpaceFilter_FiltersTreeAndRestoresIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateRoomAsync(home_id, "Baño", position_x: 400);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        view_model.SpaceFilterText = "Coc";

        Assert.Single(view_model.SpaceTree);
        Assert.Single(view_model.SpaceTree[0].Children);
        Assert.Equal("Cocina", view_model.SpaceTree[0].Children[0].Name);
        Assert.False(view_model.IsSpaceTreeEmpty);
        Assert.False(view_model.IsSpaceFilterEmpty);

        view_model.SpaceFilterText = "ZZZ";

        Assert.Empty(view_model.SpaceTree);
        Assert.True(view_model.IsSpaceTreeEmpty);
        Assert.Contains("Ningún", view_model.SpaceTreeEmptyMessage);

        view_model.SpaceFilterText = string.Empty;

        Assert.Single(view_model.SpaceTree);
        Assert.Equal(2, view_model.SpaceTree[0].Children.Count);
        Assert.True(view_model.IsSpaceFilterEmpty);
    }

    [Fact]
    public async Task PlanGridAndScaleBar_FollowTheZoom()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        Assert.NotEmpty(view_model.PlanMinorGridLines);
        Assert.NotEmpty(view_model.PlanMajorGridLines);
        Assert.Equal("Cuadrícula cada 50 cm", view_model.PlanGridLabel);
        Assert.Equal("1 m", view_model.PlanScaleBarLabel);
        Assert.Equal(40, view_model.PlanScaleBarWidth, 3);

        view_model.PlanZoom = 3.0;

        Assert.Equal("Cuadrícula cada 20 cm", view_model.PlanGridLabel);
        Assert.Equal("50 cm", view_model.PlanScaleBarLabel);
        Assert.Equal(60, view_model.PlanScaleBarWidth, 3);
        Assert.All(view_model.PlanMinorGridLines, line =>
            Assert.True(line.X1 == line.X2 || line.Y1 == line.Y2));

        view_model.PlanZoom = 0.25;

        Assert.Equal("Cuadrícula cada 200 cm", view_model.PlanGridLabel);
        Assert.Equal("5 m", view_model.PlanScaleBarLabel);
        Assert.Equal(50, view_model.PlanScaleBarWidth, 3);
    }

    [Fact]
    public async Task PlanRoomBoundary_PreservesDoorGapAfterMovingRoom()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var saved = await context.Service.SaveSpaceOpeningsAsync(new SaveSpaceOpeningsCommand(
            room_id,
            [
                new SpaceWallInput(0, 0, 400, 0, 8, 250),
                new SpaceWallInput(400, 0, 400, 400, 8, 250, [new SpaceDoorInput(100, 80, 210)]),
                new SpaceWallInput(400, 400, 0, 400, 8, 250),
                new SpaceWallInput(0, 400, 0, 0, 8, 250)
            ]));
        Assert.True(saved.IsSuccess, saved.Error?.Message);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var room = Assert.Single(view_model.PlanSpaces);
        var initial_boundary = Assert.IsType<GeometryGroup>(room.BoundaryGeometry);
        Assert.Equal(5, initial_boundary.Children.Count);

        room.MoveToCentimeters(20, 30);

        var moved_boundary = Assert.IsType<GeometryGroup>(room.BoundaryGeometry);
        Assert.Equal(5, moved_boundary.Children.Count);
    }

    [Fact]
    public async Task ZoomAndThemeCommands_UpdateState()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        Assert.Equal(1.0, view_model.PlanZoom);
        Assert.Equal(160, view_model.PlanSpaces[0].Width, 3);

        view_model.ZoomInCommand.Execute(null);
        Assert.Equal(1.15, view_model.PlanZoom, 3);
        Assert.Equal(184, view_model.PlanSpaces[0].Width, 3);
        Assert.Equal("115 %", view_model.PlanZoomLabel);

        view_model.ZoomOutCommand.Execute(null);
        Assert.Equal(160, view_model.PlanSpaces[0].Width, 3);

        view_model.PlanZoom = 99;
        Assert.Equal(3.0, view_model.PlanZoom);
        Assert.Equal(480, view_model.PlanSpaces[0].Width, 3);

        view_model.ResetZoomCommand.Execute(null);
        Assert.Equal(160, view_model.PlanSpaces[0].Width, 3);

        await view_model.ToggleThemeCommand.ExecuteAsync();
        Assert.False(context.Theme.IsDark);
        Assert.Equal(1, context.Theme.ToggleCount);
        Assert.Contains("Tema oscuro", view_model.ThemeButtonText);
        var preferences = await context.Service.GetPreferencesAsync();
        Assert.True(preferences.IsSuccess);
        Assert.Equal(ThemeMode.Light, preferences.Value!.Theme);
    }

    [Fact]
    public async Task ActivatePlanToolCommand_ChangesThePaletteSelection()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        Assert.True(view_model.IsSelectToolActive);
        Assert.Contains("WASD", view_model.PlanToolHint);

        view_model.ActivatePlanToolCommand.Execute("Rectangle");

        Assert.Equal(PlanToolKind.Rectangle, view_model.ActivePlanTool);
        Assert.True(view_model.IsRectangleToolActive);
        Assert.False(view_model.IsSelectToolActive);
        Assert.Contains("rectángulo", view_model.PlanToolHint, StringComparison.OrdinalIgnoreCase);

        view_model.ActivatePlanToolCommand.Execute("Polygon");
        Assert.True(view_model.IsPolygonToolActive);
        Assert.Contains("polígono", view_model.PlanToolHint, StringComparison.OrdinalIgnoreCase);

        view_model.ActivatePlanToolCommand.Execute("Ellipse");
        Assert.True(view_model.IsEllipseToolActive);
        Assert.Contains("óvalo", view_model.PlanToolHint, StringComparison.OrdinalIgnoreCase);

        view_model.ActivePlanTool = PlanToolKind.Ellipse;
        Assert.True(view_model.IsEllipseToolActive);

        view_model.ActivatePlanToolCommand.Execute("desconocida");
        Assert.Equal(PlanToolKind.Ellipse, view_model.ActivePlanTool);

        view_model.ActivatePlanToolCommand.Execute("Select");
        Assert.True(view_model.IsSelectToolActive);
        Assert.False(view_model.IsEllipseToolActive);
    }

    [Fact]
    public async Task FitPlanToViewport_ShrinksThePlanToTheWindow()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var zoom = view_model.FitPlanToViewport(320, 240);

        Assert.InRange(zoom, PlanViewportCalculator.minimum_zoom, 0.99);
        Assert.Equal(zoom, view_model.PlanZoom);
    }

    [Fact]
    public async Task FitPlanToViewport_KeepsOneHundredPercentForSmallPlans()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var zoom = view_model.FitPlanToViewport(4000, 3000);

        Assert.Equal(1.0, zoom);
        Assert.Equal(1.0, view_model.PlanZoom);
    }

    [Fact]
    public async Task PlanZoom_ClampsToTheExtendedMinimum()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        view_model.PlanZoom = 0.01;

        Assert.Equal(PlanViewportCalculator.minimum_zoom, view_model.PlanZoom);
    }

    [Fact]
    public async Task RotatedPlanSpace_GrowsTheOriginAndTheCanvas()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_result = await context.Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Room,
            "Salón",
            home_id,
            Width: 2000,
            Height: 300,
            Depth: 1200,
            PositionX: 0,
            PositionZ: 0,
            Color: "#224488"));
        Assert.True(room_result.IsSuccess, room_result.Error?.Message);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var plan_space = Assert.Single(view_model.PlanSpaces);
        var original_origin = view_model.PlanOriginX;
        var original_canvas = view_model.PlanCanvasWidth;

        var rotated = await view_model.RotatePlanSpaceAsync(plan_space, 45);

        Assert.True(rotated);
        Assert.True(view_model.PlanOriginX > original_origin);
        Assert.True(view_model.PlanOriginY > original_origin);
        Assert.Equal(view_model.PlanOriginX, plan_space.Left, 3);
        Assert.True(view_model.PlanCanvasWidth > original_canvas);
        Assert.True(
            view_model.PlanCanvasWidth >= plan_space.Left + plan_space.Width + PlanLayoutCalculator.margin);
    }

    [Fact]
    public async Task InitializeAsync_AppliesSavedTheme()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        await context.Service.UpdatePreferencesAsync(new UpdatePreferencesCommand(
            ThemeMode.Light,
            "es",
            UnitOfMeasure.Unit));
        var view_model = context.ViewModel;

        await view_model.InitializeAsync();

        Assert.False(context.Theme.IsDark);
        Assert.True(context.Theme.ApplyCount > 0);
    }

    [Fact]
    public async Task AddItemCommand_UsesDefaultUnitFromPreferences()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);
        await context.Service.UpdatePreferencesAsync(new UpdatePreferencesCommand(
            ThemeMode.Dark,
            "es",
            UnitOfMeasure.Kilogram));
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        context.Dialogs.ItemResults.Enqueue(null);

        await view_model.AddItemCommand.ExecuteAsync();

        Assert.NotNull(context.Dialogs.LastItemContext);
        Assert.Equal(UnitOfMeasure.Kilogram, context.Dialogs.LastItemContext!.DefaultUnit);
    }

    [Fact]
    public async Task OpenPreferencesCommand_ReloadsPreferencesWhenDialogSucceeds()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        context.Dialogs.PreferencesResult = true;

        await view_model.OpenPreferencesCommand.ExecuteAsync();

        Assert.Contains("Preferencias actualizadas", view_model.StatusMessage);
    }

    [Fact]
    public async Task ChangePasswordCommand_UpdatesStatusWhenDialogSucceeds()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        context.Dialogs.ChangePasswordResult = true;

        view_model.ChangePasswordCommand.Execute(null);

        Assert.Contains("Contraseña actualizada", view_model.StatusMessage);
    }

    [Fact]
    public async Task AddItemCommand_WithoutStorableSpaces_IsDisabled()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateHomeAsync();

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        Assert.False(view_model.AddItemCommand.CanExecute(null));
        await view_model.AddItemCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task AddSpaceCommand_OnBox_ShowsError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);
        var shelf_id = await context.CreateShelfAsync(furniture_id);
        var box_id = await context.CreateBoxAsync(shelf_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var box_node = view_model.SpaceTree[0]
            .Children.Single()
            .Children.Single()
            .Children.Single()
            .Children.Single();

        await view_model.SelectSpaceAsync(box_node);

        Assert.Equal(box_id, view_model.SelectedSpace?.Id);
        await view_model.AddSpaceCommand.ExecuteAsync();

        Assert.Contains("no admite subespacios", Assert.Single(context.Dialogs.Errors));
    }

    [Fact]
    public async Task DemoData_IsSearchableThroughDesktopService()
    {
        var data_directory = Path.Combine(
            Path.GetTempPath(),
            "home-inventory-desktop-tests",
            Guid.NewGuid().ToString("N"));

        InventoryDatabase? database = null;
        try
        {
            database = await InventoryDatabase.InitializeAsync(data_directory, seed_demo_data: true);
            var service = new InventoryService(database);

            string search_term;
            await using (var db_context = database.CreateContext())
            {
                var first_item_name = await db_context.Items
                    .OrderBy(item => item.Name)
                    .Select(item => item.Name)
                    .FirstAsync();
                search_term = first_item_name
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .First();
            }

            var result = await service.SearchAsync(search_term);

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.NotEmpty(result.Value!.Results);
        }
        finally
        {
            database?.ClearPool();
            if (Directory.Exists(data_directory))
            {
                Directory.Delete(data_directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task MoveItemCommand_MovesLotsToSelectedTargetSpace()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa", position_x: 400);
        var item_id = await context.CreateItemAsync(kitchen_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);
        await view_model.OpenSpaceLotItemCommand.ExecuteAsync();

        Assert.Equal(kitchen_id, view_model.MoveTargetSpace?.Id);
        Assert.False(view_model.MoveItemCommand.CanExecute(null));

        view_model.MoveTargetSpace = view_model.StorableSpaces.Single(option => option.Id == pantry_id);
        Assert.True(view_model.MoveItemCommand.CanExecute(null));

        context.Dialogs.Confirmations.Enqueue(true);
        await view_model.MoveItemCommand.ExecuteAsync();

        Assert.Empty(context.Dialogs.Errors);
        var detail = await context.GetItemDetailAsync(item_id);
        var active_lots = detail.StockLots.Where(lot => lot.Status == "Active").ToList();
        Assert.NotEmpty(active_lots);
        Assert.All(active_lots, lot => Assert.Equal(pantry_id, lot.SpaceId));
        Assert.Equal(2m, active_lots.Sum(lot => lot.Quantity));
        Assert.Contains("movido", view_model.StatusMessage);
        // T-12.11: no salta al destino; sigue en el espacio que se estaba viendo.
        Assert.Equal(kitchen_id, view_model.SelectedSpace?.Id);
        Assert.Equal(pantry_id, view_model.MoveTargetSpace?.Id);
        Assert.False(view_model.MoveItemCommand.CanExecute(null));
    }

    [Fact]
    public async Task MoveItemToPlanSpaceAsync_MovesTheItemAndKeepsTheCurrentLevel()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var showcase_id = await context.CreateFurnitureAsync(kitchen_id, "Vitrina");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);

        var target = view_model.PlanSpaces.Single(plan_space => plan_space.Id == showcase_id);
        context.Dialogs.Confirmations.Enqueue(true);

        var moved = await view_model.MoveItemToPlanSpaceAsync(target, item_id);

        Assert.True(moved);
        Assert.Empty(context.Dialogs.Errors);
        Assert.Equal(kitchen_id, view_model.SelectedSpace?.Id);
        Assert.Equal(2, view_model.PlanSpaces.Count);
        Assert.Contains("Vitrina", view_model.StatusMessage);

        var source_contents = await context.Service.GetSpaceContentsAsync(cupboard_id);
        Assert.True(source_contents.IsSuccess, source_contents.Error?.Message);
        // El artículo desaparece del espacio de origen tras moverlo.
        Assert.Empty(source_contents.Value!.StockLots);

        var destination_contents = await context.Service.GetSpaceContentsAsync(showcase_id);
        Assert.True(destination_contents.IsSuccess, destination_contents.Error?.Message);
        var stored_lot = Assert.Single(destination_contents.Value!.StockLots);
        Assert.Equal(item_id, stored_lot.ItemId);
        Assert.Equal(2m, stored_lot.Quantity);
    }

    [Fact]
    public async Task MoveItemToPlanSpaceAsync_RejectsSpacesThatCannotStoreItems()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var item_id = await context.CreateItemAsync(kitchen_id, "Arroz", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var target = new PlanSpaceViewModel(new PlanSpaceGeometry(
            Guid.NewGuid(),
            "Casa",
            SpaceType.Home,
            "#224488",
            0,
            0,
            100,
            80,
            0m,
            1));

        var moved = await view_model.MoveItemToPlanSpaceAsync(target, item_id);

        Assert.False(moved);
        Assert.Contains("no puede almacenar", view_model.StatusMessage);
        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task MoveItemToPlanSpaceAsync_DoesNotMoveAnItemThatIsAlreadyThere()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);

        var target = view_model.PlanSpaces.Single(plan_space => plan_space.Id == cupboard_id);

        var moved = await view_model.MoveItemToPlanSpaceAsync(target, item_id);

        Assert.False(moved);
        Assert.Contains("ya está", view_model.StatusMessage);
        Assert.Empty(context.Dialogs.Confirmations);
        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task MoveItemToPlanSpaceAsync_KeepsTheItemWhenTheMoveIsCancelled()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var showcase_id = await context.CreateFurnitureAsync(kitchen_id, "Vitrina");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);

        var target = view_model.PlanSpaces.Single(plan_space => plan_space.Id == showcase_id);
        context.Dialogs.Confirmations.Enqueue(false);

        var moved = await view_model.MoveItemToPlanSpaceAsync(target, item_id);

        Assert.False(moved);
        Assert.Contains("cancelado", view_model.StatusMessage);
        var contents = await context.Service.GetSpaceContentsAsync(cupboard_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        Assert.Single(contents.Value!.StockLots);
    }

    [Fact]
    public async Task MoveItemToPlanSpaceAsync_ReloadsTheOpenItemDetail()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var showcase_id = await context.CreateFurnitureAsync(kitchen_id, "Vitrina");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);
        var target = view_model.PlanSpaces.Single(plan_space => plan_space.Id == showcase_id);

        await view_model.SelectSearchResultAsync(new SearchResultDto(
            item_id,
            "Arroz",
            "Alimentos",
            "Casa › Cocina › Alacena",
            2m,
            UnitOfMeasure.Unit));

        Assert.NotNull(view_model.SelectedItem);

        context.Dialogs.Confirmations.Enqueue(true);

        var moved = await view_model.MoveItemToPlanSpaceAsync(target, item_id);

        Assert.True(moved);
        Assert.NotNull(view_model.SelectedItem);
        var active_lots = view_model.SelectedItem!.Detail.StockLots
            .Where(lot => lot.Status == "Active")
            .ToList();
        Assert.NotEmpty(active_lots);
        Assert.All(active_lots, lot => Assert.Equal(showcase_id, lot.SpaceId));
        Assert.Contains("Vitrina", view_model.SelectedItem.LocationPath);
    }

    [Fact]
    public async Task MoveItemToPlanSpaceAsync_ReportsItemsThatDoNotExist()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var target = new PlanSpaceViewModel(new PlanSpaceGeometry(
            Guid.NewGuid(),
            "Estante",
            SpaceType.Shelf,
            "#224488",
            0,
            0,
            100,
            80,
            0m,
            1));

        var moved = await view_model.MoveItemToPlanSpaceAsync(target, Guid.NewGuid());

        Assert.False(moved);
        Assert.False(string.IsNullOrWhiteSpace(view_model.StatusMessage));
        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task MoveItemToPlanSpaceAsync_RejectsItemsWithoutActiveLots()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var showcase_id = await context.CreateFurnitureAsync(kitchen_id, "Vitrina");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 1);

        var detail = await context.GetItemDetailAsync(item_id);
        var removal = await context.Service.RemoveStockAsync(
            new RemoveStockCommand(detail.StockLots.Single().Id, 1, "Prueba"));
        Assert.True(removal.IsSuccess, removal.Error?.Message);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);

        var target = view_model.PlanSpaces.Single(plan_space => plan_space.Id == showcase_id);
        var moved = await view_model.MoveItemToPlanSpaceAsync(target, item_id);

        Assert.False(moved);
        Assert.Contains("lotes activos", view_model.StatusMessage);
        Assert.Empty(context.Dialogs.Confirmations);
    }

    [Fact]
    public async Task MoveItemToPlanSpaceAsync_ShowsAnErrorWhenTheSpaceNoLongerExists()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var target = new PlanSpaceViewModel(new PlanSpaceGeometry(
            Guid.NewGuid(),
            "Fantasma",
            SpaceType.Shelf,
            "#224488",
            0,
            0,
            100,
            80,
            0m,
            1));
        context.Dialogs.Confirmations.Enqueue(true);

        var moved = await view_model.MoveItemToPlanSpaceAsync(target, item_id);

        Assert.False(moved);
        var error = Assert.Single(context.Dialogs.Errors);
        Assert.Equal(error, view_model.StatusMessage);
    }

    [Fact]
    public async Task MovePlanSpaceToParentAsync_ReparentsAndRecordsUndo()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);
        var box_result = await context.Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Box,
            "Caja",
            room_id,
            Width: 60,
            Height: 40,
            Depth: 40,
            PositionX: 300,
            PositionZ: 300,
            Color: "#AA8844"));
        Assert.True(box_result.IsSuccess, box_result.Error?.Message);
        var box_id = box_result.Value;

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var furniture = view_model.PlanSpaces.Single(plan_space => plan_space.Id == furniture_id);
        var box = view_model.PlanSpaces.Single(plan_space => plan_space.Id == box_id);
        var target = view_model.FindPlanReparentTarget(
            box,
            furniture.Left + (furniture.Width / 2),
            furniture.Top + (furniture.Height / 2));

        Assert.Same(furniture, target);

        var moved = await view_model.MovePlanSpaceToParentAsync(box, furniture);

        Assert.True(moved);
        Assert.Contains("movido dentro de", view_model.StatusMessage);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));

        var furniture_contents = await context.Service.GetSpaceContentsAsync(furniture_id);
        Assert.True(furniture_contents.IsSuccess, furniture_contents.Error?.Message);
        Assert.Contains(furniture_contents.Value!.ChildSpaces, space => space.Id == box_id);

        await view_model.UndoPlanCommand.ExecuteAsync();

        var room_contents = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.True(room_contents.IsSuccess, room_contents.Error?.Message);
        var restored = Assert.Single(room_contents.Value!.ChildSpaces, space => space.Id == box_id);
        Assert.Equal(300, restored.PositionX);
        Assert.Equal(300, restored.PositionZ);

        await view_model.RedoPlanCommand.ExecuteAsync();

        var redo_contents = await context.Service.GetSpaceContentsAsync(furniture_id);
        Assert.True(redo_contents.IsSuccess, redo_contents.Error?.Message);
        Assert.Contains(redo_contents.Value!.ChildSpaces, space => space.Id == box_id);
    }

    [Fact]
    public async Task MovePlanSpaceToParentAsync_ShowsErrorForIncompatibleTarget()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);
        var box_result = await context.Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Box,
            "Caja",
            room_id,
            Width: 60,
            Height: 40,
            Depth: 40,
            PositionX: 300,
            PositionZ: 300,
            Color: "#AA8844"));
        Assert.True(box_result.IsSuccess, box_result.Error?.Message);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var furniture = view_model.PlanSpaces.Single(plan_space => plan_space.Id == furniture_id);
        var box = view_model.PlanSpaces.Single(plan_space => plan_space.Id == box_result.Value);

        var moved = await view_model.MovePlanSpaceToParentAsync(furniture, box);

        Assert.False(moved);
        var error = Assert.Single(context.Dialogs.Errors);
        Assert.Contains("jerarquía", error);
        Assert.Contains("jerarquía", view_model.StatusMessage);
    }

    [Fact]
    public async Task FindPlanReparentTarget_RejectsIncompatibleTargets()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);
        var box_result = await context.Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Box,
            "Caja",
            room_id,
            Width: 60,
            Height: 40,
            Depth: 40,
            PositionX: 300,
            PositionZ: 300,
            Color: "#AA8844"));
        Assert.True(box_result.IsSuccess, box_result.Error?.Message);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var furniture = view_model.PlanSpaces.Single(plan_space => plan_space.Id == furniture_id);
        var box = view_model.PlanSpaces.Single(plan_space => plan_space.Id == box_result.Value);

        Assert.Null(view_model.FindPlanReparentTarget(
            furniture,
            box.Left + (box.Width / 2),
            box.Top + (box.Height / 2)));
        Assert.Null(view_model.FindPlanReparentTarget(
            box,
            box.Left + (box.Width / 2),
            box.Top + (box.Height / 2)));
    }

    [Fact]
    public async Task MovePlanSpaceAsync_PersistsTheNewPositionInCentimeters()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);

        var moved = await view_model.MovePlanSpaceAsync(plan_space, 280, 240);

        Assert.True(moved);
        Assert.Equal(280m, plan_space.PositionX);
        Assert.Equal(240m, plan_space.PositionZ);
        Assert.Equal(24 + (280 * 0.4), plan_space.Left, 3);
        Assert.Contains("movido", view_model.StatusMessage);

        var contents = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        var stored = Assert.Single(contents.Value!.ChildSpaces);
        Assert.Equal(furniture_id, stored.Id);
        Assert.Equal(280m, stored.PositionX);
        Assert.Equal(240m, stored.PositionZ);
        Assert.Equal(stored.Version, plan_space.Version);
        Assert.True(stored.Version > 1);
    }

    [Fact]
    public async Task MovePlanSpaceAsync_KeepsCentimetersWithoutConvertingUnits()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_result = await context.Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Home,
            "Casa",
            Width: 20,
            Height: 3,
            Depth: 15,
            Color: "#224488"));
        Assert.True(home_result.IsSuccess, home_result.Error?.Message);
        var home_id = home_result.Value;

        var room_result = await context.Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Room,
            "Cocina",
            home_id,
            Width: 40,
            Height: 30,
            Depth: 40,
            PositionX: 3,
            PositionZ: 1,
            Color: "#4466AA"));
        Assert.True(room_result.IsSuccess, room_result.Error?.Message);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var plan_space = Assert.Single(view_model.PlanSpaces);
        Assert.Equal(3m, plan_space.PositionX);
        Assert.Equal(1m, plan_space.PositionZ);

        var moved = await view_model.MovePlanSpaceAsync(plan_space, 350, 250);

        Assert.True(moved);
        var contents = await context.Service.GetSpaceContentsAsync(home_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        var stored = Assert.Single(contents.Value!.ChildSpaces);
        Assert.Equal(350m, stored.PositionX);
        Assert.Equal(250m, stored.PositionZ);
        Assert.Equal(350m, plan_space.PositionX);
        Assert.Equal(250m, plan_space.PositionZ);
    }

    [Fact]
    public async Task MovePlanSpaceAsync_RevertsWhenTheSpaceChangedMeanwhile()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);
        var original_left = plan_space.Left;
        var original_top = plan_space.Top;

        // Otro cliente mueve el mueble y sube la versión antes de este arrastre.
        var concurrent_update = await context.Service.UpdateSpaceAsync(new UpdateSpaceCommand(
            furniture_id,
            "Alacena",
            PositionX: 500,
            PositionZ: 500));
        Assert.True(concurrent_update.IsSuccess, concurrent_update.Error?.Message);

        var moved = await view_model.MovePlanSpaceAsync(plan_space, 280, 240);

        Assert.False(moved);
        Assert.Equal(100m, plan_space.PositionX);
        Assert.Equal(100m, plan_space.PositionZ);
        Assert.Equal(original_left, plan_space.Left, 3);
        Assert.Equal(original_top, plan_space.Top, 3);
        Assert.Contains("cambió", view_model.StatusMessage);
    }

    [Fact]
    public async Task MovePlanSpaceAsync_RecordsUndoAndRedo()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);
        var moved = await view_model.MovePlanSpaceAsync(plan_space, 280, 240);

        Assert.True(moved);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));
        Assert.False(view_model.RedoPlanCommand.CanExecute(null));

        await view_model.UndoPlanCommand.ExecuteAsync();

        Assert.Equal(100m, plan_space.PositionX);
        Assert.Equal(100m, plan_space.PositionZ);
        Assert.Contains("restaurado", view_model.StatusMessage);
        Assert.False(view_model.UndoPlanCommand.CanExecute(null));
        Assert.True(view_model.RedoPlanCommand.CanExecute(null));

        var after_undo = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.True(after_undo.IsSuccess, after_undo.Error?.Message);
        var restored = Assert.Single(after_undo.Value!.ChildSpaces);
        Assert.Equal(100m, restored.PositionX);
        Assert.Equal(100m, restored.PositionZ);

        await view_model.RedoPlanCommand.ExecuteAsync();

        Assert.Equal(280m, plan_space.PositionX);
        Assert.Equal(240m, plan_space.PositionZ);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));
        Assert.False(view_model.RedoPlanCommand.CanExecute(null));

        var after_redo = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.True(after_redo.IsSuccess, after_redo.Error?.Message);
        var redone = Assert.Single(after_redo.Value!.ChildSpaces);
        Assert.Equal(280m, redone.PositionX);
        Assert.Equal(240m, redone.PositionZ);
    }

    [Fact]
    public async Task MovePlanSpaceAsync_DoesNotRecordFailedMoves()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);
        var concurrent_update = await context.Service.UpdateSpaceAsync(new UpdateSpaceCommand(
            furniture_id,
            "Alacena",
            PositionX: 500,
            PositionZ: 500));
        Assert.True(concurrent_update.IsSuccess, concurrent_update.Error?.Message);

        var moved = await view_model.MovePlanSpaceAsync(plan_space, 280, 240);

        Assert.False(moved);
        Assert.False(view_model.UndoPlanCommand.CanExecute(null));
        Assert.False(view_model.RedoPlanCommand.CanExecute(null));
    }

    [Fact]
    public async Task SelectSpaceByIdAsync_ClearsThePlanUndoHistory()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);
        Assert.True(await view_model.MovePlanSpaceAsync(plan_space, 280, 240));
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));

        await view_model.SelectSpaceByIdAsync(home_id);

        Assert.False(view_model.UndoPlanCommand.CanExecute(null));
        Assert.False(view_model.RedoPlanCommand.CanExecute(null));
    }

    [Fact]
    public async Task UndoPlanCommand_ReportsSpacesThatAreNoLongerInTheLevel()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);
        Assert.True(await view_model.MovePlanSpaceAsync(plan_space, 280, 240));

        view_model.PlanSpaces.Clear();
        await view_model.UndoPlanCommand.ExecuteAsync();

        Assert.Contains("nivel actual", view_model.StatusMessage);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));
    }

    [Fact]
    public async Task ResizePlanSpaceAsync_PersistsTheNewSizeAndPosition()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);
        plan_space.ApplyResize(60, 80, 220, 120);

        var resized = await view_model.ResizePlanSpaceAsync(plan_space, 60, 80, 220, 120);

        Assert.True(resized);
        Assert.Equal(60m, plan_space.PositionX);
        Assert.Equal(80m, plan_space.PositionZ);
        Assert.Equal(220m, plan_space.WidthCentimeters);
        Assert.Equal(120m, plan_space.DepthCentimeters);
        Assert.False(plan_space.HasUncommittedLayout);
        Assert.Contains("redimensionado", view_model.StatusMessage);

        var contents = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        var stored = Assert.Single(contents.Value!.ChildSpaces);
        Assert.Equal(furniture_id, stored.Id);
        Assert.Equal(60m, stored.PositionX);
        Assert.Equal(80m, stored.PositionZ);
        Assert.Equal(220m, stored.Width);
        Assert.Equal(120m, stored.Depth);
        Assert.Equal(stored.Version, plan_space.Version);
    }

    [Fact]
    public async Task ResizePlanSpaceAsync_PersistsCentimetersWithoutConvertingUnits()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_result = await context.Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Home,
            "Casa",
            Width: 20,
            Height: 3,
            Depth: 15,
            Color: "#224488"));
        Assert.True(home_result.IsSuccess, home_result.Error?.Message);

        var room_result = await context.Service.CreateSpaceAsync(new CreateSpaceCommand(
            SpaceType.Room,
            "Cocina",
            home_result.Value,
            Width: 40,
            Height: 30,
            Depth: 40,
            PositionX: 3,
            PositionZ: 1,
            Color: "#4466AA"));
        Assert.True(room_result.IsSuccess, room_result.Error?.Message);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var plan_space = Assert.Single(view_model.PlanSpaces);
        plan_space.ApplyResize(250, 120, 450, 350);

        var resized = await view_model.ResizePlanSpaceAsync(plan_space, 250, 120, 450, 350);

        Assert.True(resized);
        var contents = await context.Service.GetSpaceContentsAsync(home_result.Value);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        var stored = Assert.Single(contents.Value!.ChildSpaces);
        Assert.Equal(250m, stored.PositionX);
        Assert.Equal(120m, stored.PositionZ);
        Assert.Equal(450m, stored.Width);
        Assert.Equal(350m, stored.Depth);
        Assert.Equal(250m, plan_space.PositionX);
        Assert.Equal(450m, plan_space.WidthCentimeters);
    }

    [Fact]
    public async Task RotatePlanSpaceAsync_PersistsTheRotation()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);
        plan_space.ApplyRotation(45);

        var rotated = await view_model.RotatePlanSpaceAsync(plan_space, plan_space.RotationYDegrees);

        Assert.True(rotated);
        Assert.Equal(45m, plan_space.RotationYDegrees);
        Assert.Equal(45, plan_space.RotationAngle, 3);
        Assert.False(plan_space.HasUncommittedLayout);
        Assert.Contains("rotado", view_model.StatusMessage);

        var contents = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        var stored = Assert.Single(contents.Value!.ChildSpaces);
        Assert.Equal(furniture_id, stored.Id);
        Assert.Equal(45m, stored.RotationYDegrees);
        Assert.Equal(stored.Version, plan_space.Version);
    }

    [Fact]
    public async Task RotatePlanSpaceAsync_RotatesContainedSpacesAroundParent()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var room = view_model.PlanSpaces.Single(plan_space => plan_space.Id == room_id);
        var furniture = view_model.PlanSpaces.Single(plan_space => plan_space.Id == furniture_id);

        var rotated = await view_model.RotatePlanSpaceAsync(room, 90);

        Assert.True(rotated);
        Assert.Equal(90, room.RotationYDegrees);
        Assert.Equal(195, furniture.PositionX);
        Assert.Equal(145, furniture.PositionZ);
        Assert.Equal(90, furniture.RotationYDegrees);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));

        var contents = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        var stored = Assert.Single(contents.Value!.ChildSpaces);
        Assert.Equal(195, stored.PositionX);
        Assert.Equal(145, stored.PositionZ);
        Assert.Equal(90, stored.RotationYDegrees);

        await view_model.UndoPlanCommand.ExecuteAsync();

        var restored = await context.Service.GetSpaceContentsAsync(room_id);
        Assert.True(restored.IsSuccess, restored.Error?.Message);
        var restored_furniture = Assert.Single(restored.Value!.ChildSpaces);
        Assert.Equal(100, restored_furniture.PositionX);
        Assert.Equal(100, restored_furniture.PositionZ);
        Assert.Equal(0, restored_furniture.RotationYDegrees);
        var home_contents = await context.Service.GetSpaceContentsAsync(home_id);
        Assert.True(home_contents.IsSuccess, home_contents.Error?.Message);
        var restored_room = Assert.Single(home_contents.Value!.ChildSpaces, space => space.Id == room_id);
        Assert.Equal(0, restored_room.RotationYDegrees);
    }

    [Fact]
    public async Task RotatePlanSpaceAsync_RevertsWhenTheSpaceChangedMeanwhile()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);
        plan_space.ApplyRotation(90);

        var concurrent_update = await context.Service.UpdateSpaceAsync(new UpdateSpaceCommand(
            furniture_id,
            "Alacena",
            PositionX: 500,
            PositionZ: 500));
        Assert.True(concurrent_update.IsSuccess, concurrent_update.Error?.Message);

        var rotated = await view_model.RotatePlanSpaceAsync(plan_space, 90);

        Assert.False(rotated);
        Assert.Equal(0m, plan_space.RotationYDegrees);
        Assert.False(plan_space.HasUncommittedLayout);
        Assert.Contains("cambió", view_model.StatusMessage);
    }

    [Fact]
    public async Task SelectPlanSpace_HighlightsTheSpaceAndUpdatesTheStatus()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceAsync(view_model.SpaceTree[0].Children.Single());

        var plan_space = Assert.Single(view_model.PlanSpaces);

        view_model.SelectPlanSpace(plan_space);
        view_model.SelectPlanSpace(plan_space);

        Assert.True(plan_space.IsSelected);
        Assert.True(view_model.HasSelectedPlanSpace);
        Assert.Same(plan_space, view_model.SelectedPlanSpace);
        Assert.Contains("seleccionado", view_model.StatusMessage);
        Assert.Contains("100 × 100 cm", view_model.StatusMessage);

        view_model.SelectPlanSpace(null);

        Assert.False(plan_space.IsSelected);
        Assert.False(view_model.HasSelectedPlanSpace);
        Assert.Null(view_model.SelectedPlanSpace);
        Assert.Contains("Ningún", view_model.StatusMessage);
    }

    [Fact]
    public async Task SelectPlanWall_ShowsOnlyWallDeletionAndRemovesTheSelectedWall()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);

        view_model.SelectPlanWall(0);

        Assert.True(view_model.HasSelectedPlanWall);
        Assert.False(view_model.HasSelectedSpace);
        Assert.Equal("Pared 1", view_model.SelectedPlanWallTitle);
        Assert.True(view_model.DeleteSelectedPlanWallCommand.CanExecute(null));
        Assert.False(view_model.EditDetailSpaceCommand.CanExecute(null));
        Assert.False(view_model.DeleteDetailSpaceCommand.CanExecute(null));
        Assert.False(view_model.AddDetailSpaceCommand.CanExecute(null));
        Assert.False(view_model.AddDetailItemCommand.CanExecute(null));

        await view_model.DeleteSelectedPlanWallCommand.ExecuteAsync();

        var remaining = await context.Service.GetSpaceOpeningsAsync(room_id);
        Assert.True(remaining.IsSuccess, remaining.Error?.Message);
        Assert.Equal(3, remaining.Value!.Count);
        Assert.False(view_model.HasSelectedPlanWall);
        Assert.True(view_model.HasSelectedSpace);
        Assert.Equal(room_id, view_model.SelectedDetailSpace?.Id);
    }

    [Fact]
    public async Task EnsurePlanCanvasFits_GrowsTheCanvasWithoutShrinkingIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var original_width = view_model.PlanCanvasWidth;
        var original_height = view_model.PlanCanvasHeight;
        var room = Assert.Single(view_model.PlanSpaces);

        view_model.EnsurePlanCanvasFits();

        Assert.Equal(original_width, view_model.PlanCanvasWidth);
        Assert.Equal(original_height, view_model.PlanCanvasHeight);

        room.MoveToCentimeters(5000, 5000);
        view_model.EnsurePlanCanvasFits();

        Assert.True(view_model.PlanCanvasWidth > original_width);
        Assert.True(view_model.PlanCanvasHeight > original_height);
    }

    [Fact]
    public async Task Plan_ShowsSpacesInsideSpacesWithTheirRelativePosition()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina", position_x: 100, position_z: 100);
        var furniture_id = await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        // El hogar se ve con su habitación y, dentro, el mueble anidado.
        Assert.Equal(2, view_model.PlanSpaces.Count);

        var room = view_model.PlanSpaces.Single(space => space.Id == room_id);
        Assert.False(room.IsNested);
        Assert.True(room.IsInteractive);
        Assert.Equal(24 + (100 * 0.4), room.Left, 3);

        var furniture = view_model.PlanSpaces.Single(space => space.Id == furniture_id);
        Assert.True(furniture.IsNested);
        Assert.False(furniture.IsInteractive);
        Assert.Equal(1, furniture.NestingLevel);
        // Posición absoluta (100 + 100) relativa al hogar.
        Assert.Equal(24 + (200 * 0.4), furniture.Left, 3);
        Assert.Equal(24 + (200 * 0.4), furniture.Top, 3);
    }

    [Fact]
    public async Task SelectingASpace_DoesNotDrawAFixedParentContainer()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        await context.CreateFurnitureAsync(room_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);

        Assert.False(view_model.HasPlanContainer);
        Assert.Equal(400 * 0.4, view_model.PlanContainerWidth, 3);
        Assert.Equal(400 * 0.4, view_model.PlanContainerHeight, 3);
        Assert.False(view_model.PlanContainerGeometry.IsEmpty());
        Assert.Contains("Cocina", view_model.PlanContainerLabel);
        Assert.Contains("400", view_model.PlanContainerLabel);
    }

    [Fact]
    public async Task SnapPlanPosition_JoinsTheMovingSpaceToTheNearestNeighbor()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id, "Cocina", position_x: 0, position_z: 0);
        var bathroom_id = await context.CreateRoomAsync(home_id, "Baño", position_x: 500, position_z: 0);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var bathroom = view_model.PlanSpaces.Single(space => space.Id == bathroom_id);
        var (x, z) = view_model.SnapPlanPosition(bathroom, 392, 0);

        // El borde derecho de la cocina está en 400 cm.
        Assert.Equal(400m, x);
        Assert.Equal(0m, z);
    }

    [Fact]
    public async Task AddPlanSpaceAtAsync_UsesTheClickedPositionAndShape()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        context.Dialogs.SpaceResults.Enqueue(new SpaceEditorResult(
            SpaceType.Room,
            "Baño",
            "Baño principal",
            "#44AA88",
            300,
            250,
            300,
            297.2m,
            198.4m,
            home_id,
            SpaceShapeKind.Ellipse));

        var created_id = await view_model.AddPlanSpaceAtAsync(297.2m, 198.4m, SpaceShapeKind.Ellipse);

        Assert.NotNull(created_id);
        Assert.Equal(home_id, view_model.SelectedSpace?.Id);
        Assert.Contains(view_model.PlanSpaces, plan_space => plan_space.Id == created_id);
        var editor_context = context.Dialogs.LastSpaceContext;
        Assert.NotNull(editor_context);
        Assert.Equal(297.2m, editor_context.SuggestedPositionX);
        Assert.Equal(198.4m, editor_context.SuggestedPositionZ);
        Assert.Equal(SpaceShapeKind.Ellipse, editor_context.SuggestedShapeKind);

        var contents = await context.Service.GetSpaceContentsAsync(home_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        var bathroom = contents.Value!.ChildSpaces.Single(space => space.Id == created_id);
        Assert.Equal("Baño", bathroom.Name);
        Assert.Equal(SpaceShapeKind.Ellipse, bathroom.ShapeKind);
        Assert.Equal(297.2m, bathroom.PositionX);
    }

    [Fact]
    public async Task PlanZoom_KeepsTheProportionOfTheSpaces()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var room = Assert.Single(view_model.PlanSpaces);
        var original_ratio = room.Width / room.Height;
        var original_width = room.Width;

        view_model.PlanZoom = 1.5;

        Assert.True(room.Width > original_width);
        Assert.Equal(original_ratio, room.Width / room.Height, 6);
    }

    [Fact]
    public async Task InitializeAsync_LoadsTheUnreadNotificationCount()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var read_id = await context.CreateNotificationAsync("Aviso leído");
        await context.CreateNotificationAsync("Aviso pendiente");
        await context.Service.MarkNotificationAsReadAsync(read_id);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        Assert.Equal(1, view_model.UnreadNotificationCount);
        Assert.True(view_model.HasUnreadNotifications);
        Assert.Equal("1", view_model.NotificationBadgeText);
    }

    [Fact]
    public async Task InitializeAsync_WithoutNotifications_HidesTheBellBadge()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = context.ViewModel;

        await view_model.InitializeAsync();

        Assert.Equal(0, view_model.UnreadNotificationCount);
        Assert.False(view_model.HasUnreadNotifications);
        Assert.Equal("0", view_model.NotificationBadgeText);
    }

    [Fact]
    public async Task OpenNotificationsCommand_RefreshesTheCounterAndStatus()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await context.CreateNotificationAsync("Aviso nuevo");
        context.Dialogs.NotificationsResult = true;

        await view_model.OpenNotificationsCommand.ExecuteAsync();

        Assert.Equal(1, context.Dialogs.NotificationsOpenCount);
        Assert.Equal(1, view_model.UnreadNotificationCount);
        Assert.Contains("Notificaciones actualizadas", view_model.StatusMessage);
    }

    [Fact]
    public async Task OpenNotificationsCommand_WithoutChanges_OnlyRefreshesTheCounter()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var previous_status = view_model.StatusMessage;

        await view_model.OpenNotificationsCommand.ExecuteAsync();

        Assert.Equal(1, context.Dialogs.NotificationsOpenCount);
        Assert.Equal(previous_status, view_model.StatusMessage);
    }

    [Fact]
    public async Task OpenScene3DCommand_OpensTheLayoutOfTheCurrentSpace()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        await view_model.OpenScene3DCommand.ExecuteAsync();

        Assert.True(view_model.IsScene3DMode);
        Assert.False(view_model.IsPlan2DMode);
        Assert.Equal("VISTA 3D", view_model.PlanAreaTitle);
        Assert.Equal(home_id, view_model.Scene3DViewedSpaceId);
        Assert.Null(view_model.Scene3DHighlightSpaceId);
        Assert.Equal(1, view_model.Scene3DRevision);
        Assert.Contains(view_model.Scene3DLayout, item => item.Id == home_id);
        Assert.Contains(view_model.Scene3DLayout, item => item.Id == room_id);
    }

    [Fact]
    public async Task OpenScene3DCommand_InALevelWithoutChildren_ShowsTheCurrentSpace()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(room_id);

        await view_model.OpenScene3DCommand.ExecuteAsync();

        Assert.True(view_model.IsScene3DMode);
        Assert.Equal(room_id, view_model.Scene3DViewedSpaceId);
        Assert.Null(view_model.Scene3DHighlightSpaceId);
        Assert.Contains(view_model.Scene3DLayout, item => item.Id == room_id);
        Assert.DoesNotContain(view_model.Scene3DLayout, item => item.Id == home_id);
    }

    [Fact]
    public async Task OpenScene3DCommand_IncludesTheNestedDescendantsInTheLayout()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        await view_model.OpenScene3DCommand.ExecuteAsync();

        Assert.True(view_model.IsScene3DMode);
        Assert.Equal(home_id, view_model.Scene3DViewedSpaceId);
        Assert.Contains(view_model.Scene3DLayout, item => item.Id == furniture_id);
    }

    [Fact]
    public async Task UpdateScene3DSpaceAsync_PersistsLocalPositionAndAllThreeDimensions()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, position_x: 40, position_z: 50);
        var furniture_id = await context.CreateFurnitureAsync(room_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.OpenScene3DCommand.ExecuteAsync();

        var updated = await view_model.UpdateScene3DSpaceAsync(new Scene3DSpaceTransform(
            furniture_id,
            PositionX: 180,
            PositionY: 25,
            PositionZ: 200,
            Width: 130,
            Height: 210,
            Depth: 65,
            RotationYDegrees: 35));

        var layout_result = await context.Service.GetSpaceLayoutAsync(home_id);
        Assert.True(updated, view_model.StatusMessage);
        Assert.True(layout_result.IsSuccess);
        var furniture = Assert.Single(layout_result.Value!, item => item.Id == furniture_id);
        Assert.Equal(180, furniture.AbsoluteX);
        Assert.Equal(25, furniture.AbsoluteY);
        Assert.Equal(200, furniture.AbsoluteZ);
        Assert.Equal(130, furniture.Width);
        Assert.Equal(210, furniture.Height);
        Assert.Equal(65, furniture.Depth);
        Assert.Equal(35, furniture.RotationYDegrees);
        Assert.Contains("actualizado desde la vista 3D", view_model.StatusMessage);
    }

    [Fact]
    public async Task UpdateScene3DSpaceAsync_PreservesSelectionAndSupportsUndoAndRedo()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id);
        var furniture_id = await context.CreateFurnitureAsync(room_id);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.OpenScene3DCommand.ExecuteAsync();
        await view_model.SelectSharedSpaceAsync(furniture_id);

        var before_result = await context.Service.GetSpaceLayoutAsync(home_id);
        Assert.True(before_result.IsSuccess);
        var before = Assert.Single(before_result.Value!, item => item.Id == furniture_id);
        var transform = new Scene3DSpaceTransform(
            furniture_id,
            PositionX: 180,
            PositionY: 25,
            PositionZ: 200,
            Width: 130,
            Height: 210,
            Depth: 65,
            RotationYDegrees: 35);

        var updated = await view_model.UpdateScene3DSpaceAsync(transform);

        Assert.True(updated, view_model.StatusMessage);
        Assert.Equal(furniture_id, view_model.Scene3DSelectedSpaceId);
        Assert.True(view_model.UndoPlanCommand.CanExecute(null));
        await view_model.UndoPlanCommand.ExecuteAsync();

        var undone_result = await context.Service.GetSpaceLayoutAsync(home_id);
        Assert.True(undone_result.IsSuccess);
        var undone = Assert.Single(undone_result.Value!, item => item.Id == furniture_id);
        Assert.Equal(before.AbsoluteX, undone.AbsoluteX);
        Assert.Equal(before.AbsoluteY, undone.AbsoluteY);
        Assert.Equal(before.AbsoluteZ, undone.AbsoluteZ);
        Assert.Equal(before.Width, undone.Width);
        Assert.Equal(before.Height, undone.Height);
        Assert.Equal(before.Depth, undone.Depth);
        Assert.Equal(before.RotationYDegrees, undone.RotationYDegrees);
        Assert.Equal(furniture_id, view_model.Scene3DSelectedSpaceId);

        await view_model.RedoPlanCommand.ExecuteAsync();
        var redone_result = await context.Service.GetSpaceLayoutAsync(home_id);
        Assert.True(redone_result.IsSuccess);
        var redone = Assert.Single(redone_result.Value!, item => item.Id == furniture_id);
        Assert.Equal(transform.PositionX, redone.AbsoluteX);
        Assert.Equal(transform.PositionY, redone.AbsoluteY);
        Assert.Equal(transform.PositionZ, redone.AbsoluteZ);
        Assert.Equal(transform.Width, redone.Width);
        Assert.Equal(transform.Height, redone.Height);
        Assert.Equal(transform.Depth, redone.Depth);
        Assert.Equal(transform.RotationYDegrees, redone.RotationYDegrees);
        Assert.Equal(furniture_id, view_model.Scene3DSelectedSpaceId);
    }

    [Fact]
    public async Task OpenScene3DCommand_PassesTheSearchHighlightToTheScene()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var item_id = await context.CreateItemAsync(kitchen_id, "Arroz", quantity: 1);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSearchResultAsync(new SearchResultDto(
            item_id,
            "Arroz",
            "Comida",
            "Casa › Cocina",
            1m,
            UnitOfMeasure.Unit));

        await view_model.OpenScene3DCommand.ExecuteAsync();

        Assert.True(view_model.IsScene3DMode);
        Assert.Equal(home_id, view_model.Scene3DViewedSpaceId);
        Assert.Equal(kitchen_id, view_model.Scene3DHighlightSpaceId);
    }

    [Fact]
    public async Task OpenScene3DCommand_LoadsTheArticleCountsOfTheLevel()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        await context.CreateItemAsync(room_id, "Arroz", quantity: 2);
        await context.CreateItemAsync(furniture_id, "Café", quantity: 3);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        await view_model.OpenScene3DCommand.ExecuteAsync();

        Assert.Equal(1, view_model.Scene3DItemCounts[room_id]);
        Assert.Equal(1, view_model.Scene3DItemCounts[furniture_id]);
    }

    [Fact]
    public async Task OpenScene3DCommand_WithoutArticles_LeavesTheCountsEmpty()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id, "Cocina");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        await view_model.OpenScene3DCommand.ExecuteAsync();

        Assert.Empty(view_model.Scene3DItemCounts);
    }

    [Fact]
    public async Task SelectingAnotherSpaceWhileIn3DMode_RefreshesTheArticleCounts()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateItemAsync(room_id, "Arroz", quantity: 1);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.OpenScene3DCommand.ExecuteAsync();

        await view_model.SelectSpaceByIdAsync(room_id);

        Assert.Equal(1, view_model.Scene3DItemCounts[room_id]);
    }

    [Fact]
    public async Task ShowPlan2DCommand_ReturnsToThePlan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.OpenScene3DCommand.ExecuteAsync();

        view_model.ShowPlan2DCommand.Execute(null);

        Assert.False(view_model.IsScene3DMode);
        Assert.True(view_model.IsPlan2DMode);
        Assert.Equal("PLANO 2D", view_model.PlanAreaTitle);
        Assert.Equal(home_id, view_model.Scene3DViewedSpaceId);
    }

    [Fact]
    public async Task SelectingAnotherSpaceWhileIn3DMode_RefreshesTheScene()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.OpenScene3DCommand.ExecuteAsync();

        await view_model.SelectSpaceByIdAsync(room_id);

        Assert.True(view_model.IsScene3DMode);
        Assert.Equal(room_id, view_model.Scene3DViewedSpaceId);
        Assert.Equal(2, view_model.Scene3DRevision);
        Assert.Contains(view_model.Scene3DLayout, item => item.Id == room_id);
    }

    [Fact]
    public async Task SelectingASpaceWhileIn2DMode_DoesNotBuildTheScene()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        await view_model.SelectSpaceByIdAsync(room_id);

        Assert.False(view_model.IsScene3DMode);
        Assert.Null(view_model.Scene3DViewedSpaceId);
        Assert.Equal(0, view_model.Scene3DRevision);
    }

    [Fact]
    public async Task ShowPlan2DCommand_WhenAlreadyInPlanMode_DoesNothing()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateHomeAsync();
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        var changes = 0;
        view_model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsScene3DMode))
            {
                changes++;
            }
        };

        view_model.ShowPlan2DCommand.Execute(null);

        Assert.True(view_model.IsPlan2DMode);
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task OpenScene3DCommand_WithoutSelectedSpace_DoesNothing()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var view_model = context.ViewModel;

        await view_model.OpenScene3DCommand.ExecuteAsync();

        Assert.False(view_model.IsScene3DMode);
        Assert.Null(view_model.Scene3DViewedSpaceId);
        Assert.Equal(0, view_model.Scene3DRevision);
    }

    [Fact]
    public async Task InitializeAsync_BuildsTheFlatContentTableOfTheHome()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var pantry_id = await context.CreateRoomAsync(home_id, "Despensa");
        var view_model = context.ViewModel;

        await view_model.InitializeAsync();

        Assert.Equal(2, view_model.ContentRows.Count);
        Assert.All(view_model.ContentRows, row => Assert.False(row.IsItem));
        Assert.Contains(view_model.ContentRows, row => row.SpaceId == kitchen_id);
        Assert.Contains(view_model.ContentRows, row => row.SpaceId == pantry_id);
        Assert.True(view_model.HasContentRows);
        Assert.Equal("CONTENIDO DE «Casa»", view_model.ContentTableTitle);
        Assert.Equal("2 elemento(s)", view_model.ContentTableSummary);

        var kitchen_row = view_model.ContentRows.Single(row => row.SpaceId == kitchen_id);
        Assert.Equal("Casa › Cocina", kitchen_row.LocationLabel);
        Assert.Equal("Casa", kitchen_row.SpaceName);
    }

    [Fact]
    public async Task RefreshPlanSelectionContentsAsync_ShowsTheContentsOfTheSelectedSubspace()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var stored_item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 3);
        var direct_item_id = await context.CreateItemAsync(kitchen_id, "Detergente", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        var kitchen = view_model.PlanSpaces.Single(space => space.Id == kitchen_id);
        view_model.SelectPlanSpace(kitchen);
        await view_model.RefreshPlanSelectionContentsAsync();

        Assert.Equal(kitchen_id, view_model.SelectedDetailSpace?.Id);
        Assert.True(view_model.ShowSelectedSpaceDetails);
        Assert.Equal("CONTENIDO DE «Cocina»", view_model.ContentTableTitle);
        Assert.Contains(view_model.ContentRows, row => row.SpaceId == cupboard_id);
        var direct_row = Assert.Single(view_model.ContentRows, row => row.ItemId == direct_item_id);
        Assert.Equal("1 unidad", direct_row.QuantityLabel);
        Assert.Equal("Casa › Cocina", direct_row.LocationLabel);
        Assert.DoesNotContain(view_model.ContentRows, row => row.ItemId == stored_item_id);

        var cupboard = view_model.PlanSpaces.Single(space => space.Id == cupboard_id);
        view_model.SelectPlanSpace(cupboard);
        await view_model.RefreshPlanSelectionContentsAsync();

        Assert.Equal(cupboard_id, view_model.SelectedDetailSpace?.Id);
        Assert.Equal("CONTENIDO DE «Alacena»", view_model.ContentTableTitle);
        var stored_row = Assert.Single(view_model.ContentRows);
        Assert.Equal(stored_item_id, stored_row.ItemId);
        Assert.Equal("3 unidad", stored_row.QuantityLabel);
        Assert.Equal("Casa › Cocina › Alacena", stored_row.LocationLabel);
    }

    [Fact]
    public async Task SelectContentRowAsync_ItemRowOpensTheItemDetail()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var item_id = await context.CreateItemAsync(kitchen_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);

        var row = view_model.ContentRows.Single(candidate => candidate.ItemId == item_id);
        await view_model.SelectContentRowAsync(row);

        Assert.Same(row, view_model.SelectedContentRow);
        Assert.Equal(item_id, view_model.SelectedItem?.Detail.Item.Id);
        Assert.Equal("Casa › Cocina", view_model.SelectedItem?.LocationPath);
        Assert.Contains("Arroz", view_model.StatusMessage);
    }

    [Fact]
    public async Task SelectContentRowAsync_ItemClickTakesPriorityOverThe3DSpaceSelection()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var item_id = await context.CreateItemAsync(furniture_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);
        await view_model.SelectSharedSpaceAsync(furniture_id);
        Assert.Equal(furniture_id, view_model.Scene3DSelectedSpaceId);
        Assert.True(view_model.ShowSelectedSpaceDetails);

        var row = view_model.ContentRows.Single(candidate => candidate.ItemId == item_id);
        await view_model.SelectContentRowAsync(row);

        Assert.Equal(item_id, view_model.SelectedItem?.Detail.Item.Id);
        Assert.Null(view_model.Scene3DSelectedSpaceId);
        Assert.False(view_model.ShowSelectedSpaceDetails);
        Assert.True(view_model.HasSelectedItem);
        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task SelectContentRowAsync_SpaceRowSelectsItInThePlan()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);

        var row = view_model.ContentRows.Single(candidate => candidate.SpaceId == cupboard_id);
        await view_model.SelectContentRowAsync(row);

        var cupboard = view_model.PlanSpaces.Single(space => space.Id == cupboard_id);
        Assert.True(cupboard.IsSelected);
        Assert.Equal(cupboard_id, view_model.SelectedPlanSpace?.Id);
        Assert.Equal("CONTENIDO DE «Alacena»", view_model.ContentTableTitle);
        Assert.Empty(view_model.ContentRows);
        Assert.False(view_model.HasContentRows);
    }

    [Fact]
    public async Task SelectSharedSpaceAsync_SharesTheSelectionAndRefreshesTheTable()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 2);
        var direct_item_id = await context.CreateItemAsync(kitchen_id, "Detergente", quantity: 1);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);

        await view_model.SelectSharedSpaceAsync(cupboard_id);

        Assert.Equal(cupboard_id, view_model.SelectedPlanSpace?.Id);
        Assert.Contains(
            view_model.PlanSpaces,
            space => space.Id == cupboard_id && space.IsSelected);
        Assert.Equal("CONTENIDO DE «Alacena»", view_model.ContentTableTitle);
        Assert.Single(view_model.ContentRows, row => row.ItemId == item_id);

        await view_model.SelectSharedSpaceAsync(null);

        Assert.Null(view_model.SelectedPlanSpace);
        Assert.DoesNotContain(view_model.PlanSpaces, space => space.IsSelected);
        Assert.Equal("CONTENIDO DE «Cocina»", view_model.ContentTableTitle);
        Assert.Contains(view_model.ContentRows, row => row.ItemId == direct_item_id);
    }

    [Fact]
    public async Task SelectSharedSpaceAsync_WithUnknownSpace_ClearsTheTable()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        await context.CreateRoomAsync(home_id, "Cocina");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();

        await view_model.SelectSharedSpaceAsync(Guid.NewGuid());

        Assert.Null(view_model.SelectedPlanSpace);
        Assert.Empty(view_model.ContentRows);
        Assert.False(view_model.HasContentRows);
        Assert.Equal("CONTENIDO", view_model.ContentTableTitle);
        Assert.Contains("encontr", view_model.StatusMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MoveItemToContentSpaceAsync_MovesTheItemToTheSpaceInTheTable()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        var item_id = await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(kitchen_id);
        context.Dialogs.Confirmations.Enqueue(true);

        var moved = await view_model.MoveItemToContentSpaceAsync(item_id);

        Assert.True(moved);
        Assert.Contains("Cocina", view_model.StatusMessage);
        var contents = await context.Service.GetSpaceContentsAsync(kitchen_id);
        Assert.True(contents.IsSuccess, contents.Error?.Message);
        Assert.Contains(contents.Value!.StockLots, lot => lot.ItemId == item_id);
    }

    [Fact]
    public async Task MoveItemToContentSpaceAsync_WithoutDestination_ReportsIt()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var item_id = await context.CreateItemAsync(kitchen_id, "Arroz", quantity: 2);

        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSharedSpaceAsync(Guid.NewGuid());

        var moved = await view_model.MoveItemToContentSpaceAsync(item_id);

        Assert.False(moved);
        Assert.Contains("destino", view_model.StatusMessage);
        Assert.Empty(context.Dialogs.Confirmations);
    }
}
