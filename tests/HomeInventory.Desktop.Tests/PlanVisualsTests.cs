using HomeInventory.Application.Items;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// T-12.12: planos más legibles sin perder datos ni rendimiento. Puertas con
/// arco, capas, superficie, insignias, camino al artículo buscado, sombras de
/// contacto y paredes bajas en 3D.
/// </summary>
public sealed class PlanVisualsTests
{
    [Fact]
    public void DoorLeaf_IncludesAQuarterArcFromTheOpenLeafToTheClosedPosition()
    {
        var wall = new SpaceWallDto(
            Guid.NewGuid(), 0, 0, 400, 0, 8, 250,
            [new SpaceDoorDto(Guid.NewGuid(), 100, 90, 200)]);

        var leaf = Assert.Single(PlanOpeningsBuilder.Build([wall], scale: 0.5, origin_x: 10, origin_y: 10).Doors);

        // Bisagra en (60,10), hoja abierta hasta (60,55) y cerrada hasta (105,10).
        Assert.Equal("M 60,55 A 45,45 0 0 0 105,10", leaf.Swing);
        Assert.Equal(string.Empty, PlanOpeningsBuilder.BuildSwing(0, 0, 0.1, 0, 0, 0.1));
    }

    [Fact]
    public void DoorSwing_TurnsTowardTheClosedSideWhateverTheWallDirection()
    {
        var forward = PlanOpeningsBuilder.BuildSwing(0, 0, 0, 10, 10, 0);
        var backward = PlanOpeningsBuilder.BuildSwing(0, 0, 0, 10, -10, 0);

        Assert.Contains(" 0 0 0 ", forward, StringComparison.Ordinal);
        Assert.Contains(" 0 0 1 ", backward, StringComparison.Ordinal);
    }

    [Fact]
    public void PlanSpace_ShowsAreaOnlyForRooms_AndUsesTheRealShape()
    {
        var room = new PlanSpaceViewModel(Geometry(SpaceType.Room, 400, 300));
        var oval = new PlanSpaceViewModel(Geometry(SpaceType.Room, 200, 200, SpaceShapeKind.Ellipse));
        var furniture = new PlanSpaceViewModel(Geometry(SpaceType.Furniture, 120, 60));

        Assert.Equal(12m, room.AreaSquareMeters);
        Assert.True(room.HasArea);
        Assert.Equal(3.14m, Math.Round(oval.AreaSquareMeters, 2));
        Assert.False(furniture.HasArea);
    }

    [Fact]
    public void PlanSpace_HidesNameAndBadgeWhenTheyDoNotFit()
    {
        var tiny = new PlanSpaceViewModel(Geometry(SpaceType.Box, 10, 10));
        tiny.ApplyScale(1);
        tiny.ApplyBadge(new PlanSpaceBadge(3, PlanBadgeSeverity.None, "3 artículos"));
        var large = new PlanSpaceViewModel(Geometry(SpaceType.Furniture, 200, 100));
        large.ApplyScale(1);
        large.ApplyBadge(new PlanSpaceBadge(120, PlanBadgeSeverity.Danger, "120 artículos"));

        Assert.False(tiny.CanShowName);
        Assert.False(tiny.HasBadge);
        Assert.True(large.CanShowName);
        Assert.True(large.HasBadge);
        Assert.Equal("99+", large.BadgeLabel);
        Assert.Equal(PlanBadgeSeverity.Danger, large.BadgeSeverity);
    }

    [Fact]
    public void Badges_CountItemsInContainers_AndKeepTheWorstState()
    {
        var room = Guid.NewGuid();
        var cupboard = Guid.NewGuid();
        var today = new DateOnly(2026, 12, 13);
        IReadOnlyList<ItemListRowDto> items =
        [
            Row("Leche", [cupboard, room], expiry: today.AddDays(-1)),
            Row("Arroz", [cupboard, room], is_low: true),
            Row("Sal", [room]),
            Row("Sin lugar", null)
        ];

        var badges = PlanSpaceBadges.Build(items, today);

        Assert.Equal(3, badges[room].ItemCount);
        Assert.Equal(PlanBadgeSeverity.Danger, badges[room].Severity);
        Assert.Equal("3 artículos · 1 vencido(s) · 1 bajo el mínimo", badges[room].ToolTip);
        Assert.Equal(2, badges[cupboard].ItemCount);

        var only_low = PlanSpaceBadges.Build([Row("Arroz", [cupboard], is_expiring: true)], today);
        Assert.Equal(PlanBadgeSeverity.Warning, only_low[cupboard].Severity);
        Assert.Equal("1 artículo · 1 por vencer", only_low[cupboard].ToolTip);
    }

    [Fact]
    public async Task Plan_ShowsBadges_AndSkipsTheQueryWhenTheLayerIsOff()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        await context.CreateItemAsync(cupboard_id, "Arroz", quantity: 2);
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);

        var kitchen = Assert.Single(view_model.PlanSpaces, space => space.Id == kitchen_id);
        Assert.Equal(1, kitchen.ItemCount);
        Assert.Equal("1 artículo", kitchen.BadgeToolTip);
        Assert.Equal(1, Assert.Single(view_model.PlanSpaces, space => space.Id == cupboard_id).ItemCount);

        view_model.PlanLayers.ShowBadges = false;
        await context.CreateItemAsync(cupboard_id, "Fideos");
        await view_model.RefreshPlanBadgesAsync();
        Assert.Equal(1, kitchen.ItemCount);

        view_model.PlanLayers.ShowBadges = true;
        await view_model.RefreshPlanBadgesAsync();
        Assert.Equal(2, kitchen.ItemCount);
    }

    [Fact]
    public async Task SearchResult_MarksThePathAndDimsTheRestForAWhile()
    {
        var previous_duration = MainViewModel.SearchDimDuration;
        MainViewModel.SearchDimDuration = TimeSpan.FromMilliseconds(300);
        try
        {
            await using var context = await DesktopTestContext.CreateAsync();
            var home_id = await context.CreateHomeAsync();
            var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
            var bath_id = await context.CreateRoomAsync(home_id, "Baño", position_x: 500);
            var cupboard_id = await context.CreateFurnitureAsync(kitchen_id, "Alacena");
            var shelf_id = await context.CreateShelfAsync(cupboard_id);
            var item_id = await context.CreateItemAsync(shelf_id, "Arroz", quantity: 2);
            var view_model = context.ViewModel;
            await view_model.InitializeAsync();

            await view_model.SelectSearchResultAsync(new SearchResultDto(
                item_id, "Arroz", "Comida", "Casa › Cocina › Alacena › Estante superior", 2m, UnitOfMeasure.Unit));

            PlanSpaceViewModel Space(Guid id) => Assert.Single(view_model.PlanSpaces, space => space.Id == id);
            Assert.True(Space(cupboard_id).IsSearchResult);
            Assert.False(Space(cupboard_id).IsOnSearchPath);
            Assert.True(Space(kitchen_id).IsOnSearchPath);
            Assert.True(Space(shelf_id).IsOnSearchPath);
            Assert.True(Space(bath_id).IsSearchDimmed);
            Assert.False(Space(kitchen_id).IsSearchDimmed);

            await Task.Delay(700);
            Assert.False(Space(bath_id).IsSearchDimmed);
            Assert.True(Space(kitchen_id).IsOnSearchPath);

            view_model.ClearSearch();
            Assert.False(Space(kitchen_id).IsOnSearchPath);
        }
        finally
        {
            MainViewModel.SearchDimDuration = previous_duration;
        }
    }

    [Fact]
    public void PlanLayers_StartShowingTheUsefulLayers_AndAskForBadgesWhenTurnedOn()
    {
        var layers = new PlanLayerOptions();
        var requested = 0;
        layers.BadgesEnabled += (_, _) => requested++;

        Assert.True(layers.ShowNames);
        Assert.True(layers.ShowArea);
        Assert.True(layers.ShowBadges);
        Assert.True(layers.ShowGrid);
        Assert.False(layers.ShowDimensions);

        layers.ShowBadges = false;
        layers.ShowBadges = true;
        layers.ShowDimensions = true;
        layers.ShowNames = false;
        layers.ShowArea = false;
        layers.ShowGrid = false;

        Assert.Equal(1, requested);
        Assert.True(layers.ShowDimensions);
        Assert.False(layers.ShowNames || layers.ShowArea || layers.ShowGrid);
    }

    [Fact]
    public void ContactShadows_OnlyUnderFurnitureOnTheFloor_InOneMesh()
    {
        var cupboard = new Scene3DBox(Guid.NewGuid(), "Alacena", 50, 100, 50, 100, 200, 40, 0, "#AA8844");
        var shelf = new Scene3DBox(Guid.NewGuid(), "Estante", 50, 20, 50, 90, 40, 30, 0, "#AA8844") { ParentId = cupboard.Id };
        var shelf_on_wall = new Scene3DBox(Guid.NewGuid(), "Repisa", 200, 150, 50, 60, 4, 20, 0, "#AA8844");
        var room = new Scene3DBox(Guid.NewGuid(), "Cocina", 200, 125, 200, 400, 250, 400, 0, "#335577", IsRoom: true);
        var floor = new Scene3DBox(Guid.Empty, "Piso", 200, -0.5, 200, 400, 1, 400, 0, "#222222", IsFloor: true);

        var casters = Scene3DContactShadows.SelectCasters([cupboard, shelf, shelf_on_wall, room, floor]);
        var mesh = Scene3DContactShadows.Build([cupboard, shelf, shelf_on_wall, room, floor]);

        Assert.Equal(cupboard.Id, Assert.Single(casters).Id);
        Assert.Equal(4, mesh.Positions.Count);
        Assert.Equal(6, mesh.TriangleIndices.Count);
        Assert.All(mesh.Positions, point => Assert.Equal(Scene3DContactShadows.lift_centimeters, point.Y, precision: 6));
        Assert.Equal(-4, mesh.Positions.Min(point => point.X), precision: 6);
        Assert.Equal(104, mesh.Positions.Max(point => point.X), precision: 6);
        Assert.True(mesh.IsFrozen);
    }

    [Fact]
    public void LowWalls_ScaleTheHeight_AndKeepAVisibleMinimum()
    {
        var viewed = new SpaceLayoutItemDto(
            Guid.NewGuid(), null, SpaceType.Room, "Sala", "#4466AA", 0, 0, 0, 400, 250, 300, 0);
        var wall = new SpaceWallDto(Guid.NewGuid(), 0, 0, 400, 0, 12, 250, []);

        var full = Assert.Single(Scene3DWallPlanner.BuildDetailed(viewed, [wall]));
        var half = Assert.Single(Scene3DWallPlanner.BuildDetailed(viewed, [wall], height_factor: 0.5));
        var low = Assert.Single(Scene3DWallPlanner.BuildDetailed(viewed, [wall], height_factor: 0.05));

        Assert.Equal(250.5, full.Box.Height, precision: 6);
        Assert.Equal(125.5, half.Box.Height, precision: 6);
        Assert.Equal(Scene3DWallPlanner.minimum_low_wall_height_centimeters + 0.5, low.Box.Height, precision: 6);
    }

    [Fact]
    public void Scene3DViewModel_ChangesWallHeightWithoutRebuildingTheBoxes()
    {
        var room_id = Guid.NewGuid();
        var room = new SpaceLayoutItemDto(
            room_id, null, SpaceType.Room, "Sala", "#4466AA", 0, 0, 0, 400, 250, 300, 0)
        {
            Walls = [new SpaceWallDto(Guid.NewGuid(), 0, 0, 400, 0, 12, 250, [])]
        };
        var view_model = new Scene3DViewModel([room], room_id);
        var boxes = view_model.Boxes;

        view_model.ApplyWallHeight(0.5);

        Assert.Same(boxes, view_model.Boxes);
        Assert.Equal(0.5, view_model.WallHeightFactor);
        Assert.All(view_model.Walls, wall => Assert.True(wall.Height < 130));
    }

    private static PlanSpaceGeometry Geometry(
        SpaceType type,
        decimal width,
        decimal depth,
        SpaceShapeKind shape = SpaceShapeKind.Rectangle) =>
        new(Guid.NewGuid(), "Espacio", type, "#4466AA", 0, 0, width, depth, 0, 1, shape);

    private static ItemListRowDto Row(
        string name,
        IReadOnlyList<Guid>? spaces,
        DateOnly? expiry = null,
        bool is_low = false,
        bool is_expiring = false) =>
        new(Guid.NewGuid(), name, Guid.NewGuid(), "Comida", "Casa", 1, UnitOfMeasure.Unit, 0, expiry, is_low, false, is_expiring, spaces);
}
