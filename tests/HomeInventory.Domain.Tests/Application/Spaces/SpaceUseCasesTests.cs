using HomeInventory.Application.Common;
using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Spaces;

public sealed class SpaceUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public SpaceUseCasesTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();

        _current_user = new CurrentUser(_user_id, _household_id);
        _clock = new TestClock(new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    // --- CU-01: CreateSpace ---

    [Fact]
    public async Task CreateSpace_Home_Success()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var command = new CreateSpaceCommand(SpaceType.Home, "Mi Casa");

        var result = await handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);

        var created = await _db_context.Spaces.FindAsync(result.Value);
        Assert.NotNull(created);
        Assert.Equal("Mi Casa", created.Name);
        Assert.Equal(SpaceType.Home, created.Type);
        Assert.Null(created.ParentId);
    }

    [Fact]
    public async Task CreateSpace_ChildSpace_Success()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_result = await handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"));
        var home_id = home_result.Value;

        var command = new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id, "Cocina principal", 10, 20, 0, 300, 250, 200, 0, "#FFAA00", 1);
        var result = await handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        var room = await _db_context.Spaces.FindAsync(result.Value);
        Assert.NotNull(room);
        Assert.Equal("Cocina", room.Name);
        Assert.Equal(home_id, room.ParentId);
        Assert.Equal("Cocina principal", room.Description);
        Assert.Equal(1, room.SortOrder);
        Assert.Equal(300, room.Width);
        Assert.Equal(4, await _db_context.SpaceWalls.CountAsync(wall => wall.SpaceId == room.Id));
    }

    [Fact]
    public async Task CreateSpace_WithPolygonShape_PersistsTheNormalizedContour()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var result = await handler.HandleAsync(new CreateSpaceCommand(
            SpaceType.Room,
            "Cocina",
            home_id,
            ShapeKind: SpaceShapeKind.Polygon,
            ShapePoints: " 0,0 ; 1,0 ; 0.5,1 "));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var stored = await _db_context.Spaces.FindAsync(result.Value);
        Assert.NotNull(stored);
        Assert.Equal(SpaceShapeKind.Polygon, stored.ShapeKind);
        Assert.Equal("0,0;1,0;0.5,1", stored.ShapePoints);
        var walls = await _db_context.SpaceWalls
            .Where(wall => wall.SpaceId == stored.Id)
            .OrderBy(wall => wall.SortOrder)
            .ToListAsync();
        Assert.Equal(3, walls.Count);
        Assert.Equal((decimal)100, walls[0].EndX);
        Assert.Equal((decimal)100, walls[1].StartX);
        Assert.All(walls, wall => Assert.Equal(SpaceWallPerimeterBuilder.standard_wall_thickness_centimeters, wall.Thickness));
    }

    [Fact]
    public async Task CreateSpace_WithEllipseShape_CreatesPerimeterWalls()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var result = await handler.HandleAsync(new CreateSpaceCommand(
            SpaceType.Room,
            "Sala ovalada",
            home_id,
            Width: 400,
            Height: 250,
            Depth: 300,
            ShapeKind: SpaceShapeKind.Ellipse));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var walls = await _db_context.SpaceWalls
            .Where(wall => wall.SpaceId == result.Value)
            .ToListAsync();
        Assert.True(walls.Count > 4);
        Assert.All(walls, wall => Assert.Equal(250, wall.Height));
    }

    [Fact]
    public async Task CreateSpace_WithInvalidPolygonShape_FailsValidation()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var result = await handler.HandleAsync(new CreateSpaceCommand(
            SpaceType.Room,
            "Cocina",
            home_id,
            ShapeKind: SpaceShapeKind.Polygon,
            ShapePoints: "0,0;1,1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.InvalidShape", result.Error!.Code);
        Assert.Empty(_db_context.Spaces.Where(space => space.Name == "Cocina"));
    }

    [Fact]
    public async Task CreateSpace_HomeWithParent_FailsInvalidParent()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var command = new CreateSpaceCommand(SpaceType.Home, "Casa 2", Guid.NewGuid());

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.InvalidParent", result.Error!.Code);
    }

    [Fact]
    public async Task CreateSpace_ChildWithoutParent_FailsInvalidParent()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var command = new CreateSpaceCommand(SpaceType.Room, "Habitación sin casa", null);

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.InvalidParent", result.Error!.Code);
    }

    [Fact]
    public async Task CreateSpace_MissingParent_FailsParentNotFound()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var command = new CreateSpaceCommand(SpaceType.Room, "Habitación", Guid.NewGuid());

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.ParentNotFound", result.Error!.Code);
    }

    [Fact]
    public async Task CreateSpace_InvalidHierarchy_FailsInvalidParent()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;

        // Shelf inside Room directly is not allowed (Shelf must be inside Furniture)
        var command = new CreateSpaceCommand(SpaceType.Shelf, "Estante", room_id);
        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.InvalidParent", result.Error!.Code);
    }

    [Fact]
    public async Task CreateSpace_EmptyName_FailsNameRequired()
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var command = new CreateSpaceCommand(SpaceType.Home, "   ");

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.NameRequired", result.Error!.Code);
    }

    // --- CU-02: UpdateSpace ---

    [Fact]
    public async Task UpdateSpace_ValidData_Success()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var space_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var update_handler = new UpdateSpaceHandler(_db_context, _clock);
        var command = new UpdateSpaceCommand(space_id, "Casa Renovada", "Nueva descripción", 15, 25, 35, 120, 130, 140, 90, "#123456", 5);

        var result = await update_handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        var updated = await _db_context.Spaces.FindAsync(space_id);
        Assert.NotNull(updated);
        Assert.Equal("Casa Renovada", updated.Name);
        Assert.Equal("Nueva descripción", updated.Description);
        Assert.Equal(15, updated.PositionX);
        Assert.Equal(120, updated.Width);
        Assert.Equal(90, updated.RotationYDegrees);
        Assert.Equal("#123456", updated.Color);
        Assert.Equal(5, updated.SortOrder);
    }

    [Fact]
    public async Task UpdateSpace_NotFound_Fails()
    {
        var handler = new UpdateSpaceHandler(_db_context, _clock);
        var command = new UpdateSpaceCommand(Guid.NewGuid(), "Nombre");

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task UpdateSpace_EmptyName_FailsNameRequired()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var space_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var update_handler = new UpdateSpaceHandler(_db_context, _clock);
        var command = new UpdateSpaceCommand(space_id, "");

        var result = await update_handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.NameRequired", result.Error!.Code);
    }

    [Fact]
    public async Task UpdateSpace_StaleVersion_FailsConflict()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var space_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var update_handler = new UpdateSpaceHandler(_db_context, _clock);
        var command = new UpdateSpaceCommand(
            space_id,
            "Casa Renovada",
            ExpectedVersion: 99);

        var result = await update_handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Concurrency.VersionMismatch", result.Error!.Code);
        var unchanged = await _db_context.Spaces.FindAsync(space_id);
        Assert.NotNull(unchanged);
        Assert.Equal("Casa", unchanged.Name);
    }

    [Fact]
    public async Task UpdateSpace_MatchingVersion_ReturnsNewVersion()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var space_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var original = await _db_context.Spaces.FindAsync(space_id);
        var original_version = original!.Version;

        var update_handler = new UpdateSpaceHandler(_db_context, _clock);
        var result = await update_handler.HandleAsync(
            new UpdateSpaceCommand(space_id, "Casa Renovada", ExpectedVersion: original_version));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value > original_version);
    }

    // --- CU-03: MoveSpace ---

    [Fact]
    public async Task MoveSpace_ValidParent_Success()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home1_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa 1"))).Value;
        var home2_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa 2"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Dormitorio", home1_id))).Value;

        var move_handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await move_handler.HandleAsync(new MoveSpaceCommand(room_id, home2_id));

        Assert.True(result.IsSuccess);
        var moved_room = await _db_context.Spaces.FindAsync(room_id);
        Assert.NotNull(moved_room);
        Assert.Equal(home2_id, moved_room.ParentId);
    }

    [Fact]
    public async Task MoveSpace_MissingSpace_ReturnsNotFound()
    {
        var move_handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await move_handler.HandleAsync(new MoveSpaceCommand(Guid.NewGuid(), null));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task MoveSpace_MissingParent_ReturnsParentNotFound()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Dormitorio", home_id))).Value;

        var move_handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await move_handler.HandleAsync(new MoveSpaceCommand(room_id, Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.ParentNotFound", result.Error!.Code);
    }

    [Fact]
    public async Task MoveSpace_IncompatibleParent_ReturnsInvalidParent()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var first_room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Living", home_id))).Value;
        var second_room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;

        var move_handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await move_handler.HandleAsync(new MoveSpaceCommand(first_room_id, second_room_id));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.InvalidParent", result.Error!.Code);
    }

    [Fact]
    public async Task MoveSpace_NonHomeToRoot_ReturnsInvalidParent()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Living", home_id))).Value;

        var move_handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await move_handler.HandleAsync(new MoveSpaceCommand(room_id, null));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.InvalidParent", result.Error!.Code);
    }

    [Fact]
    public async Task MoveSpace_ToSelf_FailsCannotContainItself()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var move_handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await move_handler.HandleAsync(new MoveSpaceCommand(home_id, home_id));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.CannotContainItself", result.Error!.Code);
    }

    [Fact]
    public async Task MoveSpace_ToDescendant_FailsCannotContainDescendant()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Living", home_id))).Value;
        var furniture_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Furniture, "Estantería", room_id))).Value;

        var move_handler = new MoveSpaceHandler(_db_context, _clock);
        // Attempting to move room inside its own child (furniture)
        var result = await move_handler.HandleAsync(new MoveSpaceCommand(room_id, furniture_id));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.CannotContainDescendant", result.Error!.Code);
    }

    [Fact]
    public async Task MoveSpace_StaleVersion_FailsConflict()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home1_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa 1"))).Value;
        var home2_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa 2"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Dormitorio", home1_id))).Value;

        var move_handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await move_handler.HandleAsync(
            new MoveSpaceCommand(room_id, home2_id, ExpectedVersion: 99));

        Assert.False(result.IsSuccess);
        Assert.Equal("Concurrency.VersionMismatch", result.Error!.Code);
        var unchanged = await _db_context.Spaces.FindAsync(room_id);
        Assert.NotNull(unchanged);
        Assert.Equal(home1_id, unchanged.ParentId);
    }

    // --- CU-04: DeleteSpace ---

    [Fact]
    public async Task DeleteSpace_Empty_Success()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var delete_handler = new DeleteSpaceHandler(_db_context, _clock);
        var result = await delete_handler.HandleAsync(new DeleteSpaceCommand(home_id));

        Assert.True(result.IsSuccess);
        var active_space = await _db_context.Spaces.FirstOrDefaultAsync(s => s.Id == home_id);
        Assert.Null(active_space);

        var deleted_space = await _db_context.Spaces.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == home_id);
        Assert.NotNull(deleted_space);
        Assert.NotNull(deleted_space.DeletedAtUtc);
    }

    [Fact]
    public async Task DeleteSpace_StaleVersion_FailsConflict()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var delete_handler = new DeleteSpaceHandler(_db_context, _clock);
        var result = await delete_handler.HandleAsync(
            new DeleteSpaceCommand(home_id, ExpectedVersion: 99));

        Assert.False(result.IsSuccess);
        Assert.Equal("Concurrency.VersionMismatch", result.Error!.Code);
        Assert.NotNull(await _db_context.Spaces.FirstOrDefaultAsync(s => s.Id == home_id));
    }

    [Fact]
    public async Task DeleteSpace_WithChildrenNoCascade_FailsHasContent()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id));

        var delete_handler = new DeleteSpaceHandler(_db_context, _clock);
        var result = await delete_handler.HandleAsync(new DeleteSpaceCommand(home_id, Cascade: false));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.HasContent", result.Error!.Code);
    }

    [Fact]
    public async Task DeleteSpace_WithLotsNoCascade_FailsHasContent()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;

        var category = Category.Create(_household_id, "Comida", "food", "#00FF00", true, 14).Value!;
        _db_context.Categories.Add(category);
        var item_creation = Item.Create(_household_id, category.Id, "Arroz", "Bolsa", UnitOfMeasure.Kilogram, 1, room_id, 2, null, null, null, null).Value!;
        _db_context.Items.Add(item_creation.Item);
        _db_context.StockLots.Add(item_creation.FirstLot);
        await _db_context.SaveChangesAsync();

        var delete_handler = new DeleteSpaceHandler(_db_context, _clock);
        var result = await delete_handler.HandleAsync(new DeleteSpaceCommand(room_id, Cascade: false));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.HasContent", result.Error!.Code);
    }

    [Fact]
    public async Task DeleteSpace_WithChildrenAndLotsCascade_Success()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;

        var category = Category.Create(_household_id, "Comida", "food", "#00FF00", true, 14).Value!;
        _db_context.Categories.Add(category);
        var item_creation = Item.Create(_household_id, category.Id, "Arroz", "Bolsa", UnitOfMeasure.Kilogram, 1, room_id, 2, null, null, null, null).Value!;
        _db_context.Items.Add(item_creation.Item);
        _db_context.StockLots.Add(item_creation.FirstLot);
        await _db_context.SaveChangesAsync();

        var delete_handler = new DeleteSpaceHandler(_db_context, _clock);
        var result = await delete_handler.HandleAsync(new DeleteSpaceCommand(home_id, Cascade: true));

        Assert.True(result.IsSuccess);
        Assert.Null(await _db_context.Spaces.FirstOrDefaultAsync(s => s.Id == home_id));
        Assert.Null(await _db_context.Spaces.FirstOrDefaultAsync(s => s.Id == room_id));
        Assert.Null(await _db_context.StockLots.FirstOrDefaultAsync(l => l.Id == item_creation.FirstLot.Id));

        Assert.NotNull(await _db_context.Spaces.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == home_id));
        Assert.NotNull(await _db_context.Spaces.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == room_id));
        Assert.NotNull(await _db_context.StockLots.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.Id == item_creation.FirstLot.Id));
    }

    // --- CU-05: GetSpaceTree ---

    [Fact]
    public async Task GetSpaceTree_ReturnsHierarchicalTreeOrdered()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa", SortOrder: 0))).Value;
        var room2_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Dormitorio", home_id, SortOrder: 2))).Value;
        var room1_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id, SortOrder: 1))).Value;
        await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Furniture, "Alacena", room1_id));

        var tree_handler = new GetSpaceTreeHandler(_db_context);
        var result = await tree_handler.HandleAsync(new GetSpaceTreeQuery());

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!);
        var root = result.Value![0];
        Assert.Equal("Casa", root.Name);
        Assert.Equal(2, root.Children.Count);
        Assert.Equal("Cocina", root.Children[0].Name);
        Assert.Equal("Dormitorio", root.Children[1].Name);
        Assert.Single(root.Children[0].Children);
        Assert.Equal("Alacena", root.Children[0].Children[0].Name);
    }

    [Fact]
    public async Task GetSpaceTree_SpecificRoot_ReturnsSubtreeOnly()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;
        await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Furniture, "Alacena", room_id));

        var tree_handler = new GetSpaceTreeHandler(_db_context);
        var result = await tree_handler.HandleAsync(new GetSpaceTreeQuery(room_id));

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!);
        Assert.Equal("Cocina", result.Value![0].Name);
        Assert.Single(result.Value![0].Children);
        Assert.Equal("Alacena", result.Value![0].Children[0].Name);
    }

    // --- CU-06: GetSpaceContents ---

    [Fact]
    public async Task GetSpaceContents_ReturnsDetailsChildrenAndStockLots()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;
        var furniture_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Furniture, "Alacena", room_id))).Value;

        var category = Category.Create(_household_id, "Comida", "food", "#00FF00", true, 14).Value!;
        _db_context.Categories.Add(category);
        var item_creation = Item.Create(_household_id, category.Id, "Café Molido", "Paquete 500g", UnitOfMeasure.Package, 2, room_id, 3, new DateOnly(2027, 1, 1), null, null, null).Value!;
        _db_context.Items.Add(item_creation.Item);
        _db_context.StockLots.Add(item_creation.FirstLot);
        await _db_context.SaveChangesAsync();

        var contents_handler = new GetSpaceContentsHandler(_db_context);
        var result = await contents_handler.HandleAsync(new GetSpaceContentsQuery(room_id));

        Assert.True(result.IsSuccess);
        var contents = result.Value!;
        Assert.Equal("Cocina", contents.Space.Name);
        Assert.Single(contents.ChildSpaces);
        Assert.Equal("Alacena", contents.ChildSpaces[0].Name);
        Assert.Single(contents.StockLots);
        Assert.Equal("Café Molido", contents.StockLots[0].ItemName);
        Assert.Equal(3, contents.StockLots[0].Quantity);
        Assert.Equal(new DateOnly(2027, 1, 1), contents.StockLots[0].ExpiryDate);
    }

    [Fact]
    public async Task GetSpaceContents_ReturnsTheShapeOfTheSpace()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(
            SpaceType.Room,
            "Cocina",
            home_id,
            ShapeKind: SpaceShapeKind.Ellipse))).Value;

        var contents_handler = new GetSpaceContentsHandler(_db_context);
        var result = await contents_handler.HandleAsync(new GetSpaceContentsQuery(home_id));

        Assert.True(result.IsSuccess);
        var room = Assert.Single(result.Value!.ChildSpaces, space => space.Id == room_id);
        Assert.Equal(SpaceShapeKind.Ellipse, room.ShapeKind);
        Assert.Equal(string.Empty, room.ShapePoints);
    }

    [Fact]
    public async Task GetSpaceContents_ExcludesDepletedLots()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;

        var category = Category.Create(_household_id, "Comida", "food", "#00FF00", true, 14).Value!;
        _db_context.Categories.Add(category);
        var item_creation = Item.Create(
            _household_id,
            category.Id,
            "Café Molido",
            "Paquete 500g",
            UnitOfMeasure.Package,
            2,
            room_id,
            3,
            new DateOnly(2027, 1, 1),
            null,
            null,
            null).Value!;
        _db_context.Items.Add(item_creation.Item);
        _db_context.StockLots.Add(item_creation.FirstLot);

        var lot_result = item_creation.FirstLot.Adjust(-3, _clock.UtcNow);
        Assert.True(lot_result.IsSuccess, lot_result.Error?.Message);
        await _db_context.SaveChangesAsync();

        var contents_handler = new GetSpaceContentsHandler(_db_context);
        var result = await contents_handler.HandleAsync(new GetSpaceContentsQuery(room_id));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.StockLots);
    }

    // --- T-9.05: GetSpaceItemCounts ---

    [Fact]
    public async Task GetSpaceItemCounts_CountsDistinctItemsWithActiveStock()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;
        var furniture_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Furniture, "Alacena", room_id))).Value;

        var category = Category.Create(_household_id, "Comida", "food", "#00FF00", true, 14).Value!;
        _db_context.Categories.Add(category);
        var first = Item.Create(
            _household_id,
            category.Id,
            "Arroz",
            "Paquete 1kg",
            UnitOfMeasure.Package,
            1,
            room_id,
            2,
            null,
            null,
            null,
            null).Value!;
        var second = Item.Create(
            _household_id,
            category.Id,
            "Café",
            "Paquete 500g",
            UnitOfMeasure.Package,
            1,
            room_id,
            3,
            null,
            null,
            null,
            null).Value!;
        var third = Item.Create(
            _household_id,
            category.Id,
            "Azúcar",
            "Paquete 1kg",
            UnitOfMeasure.Package,
            0,
            furniture_id,
            1,
            null,
            null,
            null,
            null).Value!;
        _db_context.Items.AddRange(first.Item, second.Item, third.Item);
        _db_context.StockLots.AddRange(first.FirstLot, second.FirstLot, third.FirstLot);
        var second_lot = StockLot.Create(
            _household_id,
            first.Item.Id,
            room_id,
            4,
            null,
            _clock.UtcNow).Value!;
        _db_context.StockLots.Add(second_lot);
        await _db_context.SaveChangesAsync();

        var handler = new GetSpaceItemCountsHandler(_db_context);
        var result = await handler.HandleAsync(new GetSpaceItemCountsQuery());

        Assert.True(result.IsSuccess);
        var counts = result.Value!.ToDictionary(item => item.SpaceId, item => item.ItemCount);
        Assert.Equal(2, counts[room_id]);
        Assert.Equal(1, counts[furniture_id]);
        Assert.DoesNotContain(home_id, counts.Keys);
    }

    [Fact]
    public async Task GetSpaceItemCounts_IgnoresDepletedLots()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;

        var category = Category.Create(_household_id, "Comida", "food", "#00FF00", true, 14).Value!;
        _db_context.Categories.Add(category);
        var creation = Item.Create(
            _household_id,
            category.Id,
            "Arroz",
            "Paquete 1kg",
            UnitOfMeasure.Package,
            1,
            room_id,
            2,
            null,
            null,
            null,
            null).Value!;
        _db_context.Items.Add(creation.Item);
        _db_context.StockLots.Add(creation.FirstLot);
        var adjust_result = creation.FirstLot.Adjust(-2, _clock.UtcNow);
        Assert.True(adjust_result.IsSuccess, adjust_result.Error?.Message);
        await _db_context.SaveChangesAsync();

        var handler = new GetSpaceItemCountsHandler(_db_context);
        var result = await handler.HandleAsync(new GetSpaceItemCountsQuery([room_id]));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task GetSpaceItemCounts_FiltersByTheRequestedSpaces()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id))).Value;
        var other_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Sala", home_id))).Value;

        var category = Category.Create(_household_id, "Comida", "food", "#00FF00", true, 14).Value!;
        _db_context.Categories.Add(category);
        var first = Item.Create(
            _household_id,
            category.Id,
            "Arroz",
            "Paquete 1kg",
            UnitOfMeasure.Package,
            1,
            room_id,
            2,
            null,
            null,
            null,
            null).Value!;
        var second = Item.Create(
            _household_id,
            category.Id,
            "Café",
            "Paquete 500g",
            UnitOfMeasure.Package,
            1,
            other_id,
            1,
            null,
            null,
            null,
            null).Value!;
        _db_context.Items.AddRange(first.Item, second.Item);
        _db_context.StockLots.AddRange(first.FirstLot, second.FirstLot);
        await _db_context.SaveChangesAsync();

        var handler = new GetSpaceItemCountsHandler(_db_context);
        var result = await handler.HandleAsync(new GetSpaceItemCountsQuery([room_id]));

        Assert.True(result.IsSuccess);
        var count = Assert.Single(result.Value!);
        Assert.Equal(room_id, count.SpaceId);
        Assert.Equal(1, count.ItemCount);

        var empty = await handler.HandleAsync(new GetSpaceItemCountsQuery([]));

        Assert.True(empty.IsSuccess);
        Assert.Empty(empty.Value!);
    }

    // --- CU-07: GetSpaceLayout ---

    [Fact]
    public async Task GetSpaceLayout_ReturnsCalculatedAbsoluteCoordinates()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa", PositionX: 10, PositionY: 0, PositionZ: 5))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id, PositionX: 4, PositionY: 2, PositionZ: 3))).Value;
        var furniture_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Furniture, "Alacena", room_id, PositionX: 1, PositionY: 1, PositionZ: 2))).Value;

        var layout_handler = new GetSpaceLayoutHandler(_db_context, new SpaceLayoutService());
        var result = await layout_handler.HandleAsync(new GetSpaceLayoutQuery());

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value!.Count);

        var furniture_layout = result.Value!.Single(l => l.Id == furniture_id);
        Assert.Equal(15, furniture_layout.AbsoluteX);
        Assert.Equal(3, furniture_layout.AbsoluteY);
        Assert.Equal(10, furniture_layout.AbsoluteZ);
    }

    [Fact]
    public async Task GetSpaceLayout_ReturnsTheShapeOfEachSpace()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(
            SpaceType.Room,
            "Cocina",
            home_id,
            ShapeKind: SpaceShapeKind.Polygon,
            ShapePoints: "0,0;1,0;0.5,1"))).Value;

        var layout_handler = new GetSpaceLayoutHandler(_db_context, new SpaceLayoutService());
        var result = await layout_handler.HandleAsync(new GetSpaceLayoutQuery());

        Assert.True(result.IsSuccess);
        var room_layout = result.Value!.Single(l => l.Id == room_id);
        Assert.Equal(SpaceShapeKind.Polygon, room_layout.ShapeKind);
        Assert.Equal("0,0;1,0;0.5,1", room_layout.ShapePoints);
    }

    [Fact]
    public async Task GetSpaceLayout_FilteredByRoot_ReturnsOnlyDescendants()
    {
        var create_handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa", PositionX: 10, PositionY: 0, PositionZ: 5))).Value;
        var room_id = (await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Room, "Cocina", home_id, PositionX: 4, PositionY: 2, PositionZ: 3))).Value;
        await create_handler.HandleAsync(new CreateSpaceCommand(SpaceType.Furniture, "Alacena", room_id, PositionX: 1, PositionY: 1, PositionZ: 2));

        var layout_handler = new GetSpaceLayoutHandler(_db_context, new SpaceLayoutService());
        var result = await layout_handler.HandleAsync(new GetSpaceLayoutQuery(room_id));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.DoesNotContain(result.Value!, l => l.Id == home_id);
    }

    [Fact]
    public async Task GetSpaceLayout_EmptyDatabase_ReturnsEmptyList()
    {
        var layout_handler = new GetSpaceLayoutHandler(_db_context, new SpaceLayoutService());
        var result = await layout_handler.HandleAsync(new GetSpaceLayoutQuery());

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; }
    }
}
