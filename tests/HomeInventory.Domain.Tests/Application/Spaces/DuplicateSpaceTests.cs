using HomeInventory.Application.Common;
using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Spaces;

public sealed class DuplicateSpaceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly TestClock _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public DuplicateSpaceTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();
        _current_user = new CurrentUser(Guid.NewGuid(), _household_id);
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Duplicate_CopiesTheSubspacesButNotTheItems()
    {
        var (room_id, furniture_id, shelf_id) = await CreateFurnitureWithShelfAsync();
        var category = Category.Create(_household_id, "Comida", "food", "#00FF00", true, 14).Value!;
        _db_context.Categories.Add(category);
        var item = Item.Create(_household_id, category.Id, "Arroz", "Bolsa", UnitOfMeasure.Kilogram, 1, shelf_id, 2, null, null, null, null).Value!;
        _db_context.Items.Add(item.Item);
        _db_context.StockLots.Add(item.FirstLot);
        await _db_context.SaveChangesAsync();

        var result = await CreateHandler().HandleAsync(new DuplicateSpaceCommand(furniture_id, "Ropero 2"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var copy = await _db_context.Spaces.SingleAsync(space => space.Id == result.Value);
        Assert.Equal("Ropero 2", copy.Name);
        Assert.Equal(room_id, copy.ParentId);
        Assert.Equal(SpaceType.Furniture, copy.Type);
        Assert.Equal(80, copy.Width);
        Assert.Equal(200, copy.Height);
        Assert.Equal(50, copy.Depth);
        Assert.Equal(90, copy.RotationYDegrees);
        Assert.Equal("#AA5500", copy.Color);

        var copied_shelf = await _db_context.Spaces.SingleAsync(space => space.ParentId == copy.Id);
        Assert.Equal("Estante", copied_shelf.Name);
        Assert.NotEqual(shelf_id, copied_shelf.Id);
        Assert.Equal(5, copied_shelf.PositionX);
        Assert.Equal(100, copied_shelf.PositionY);

        Assert.Single(await _db_context.StockLots.ToListAsync());
        Assert.False(await _db_context.StockLots.AnyAsync(lot => lot.SpaceId == copied_shelf.Id));
    }

    [Fact]
    public async Task Duplicate_PlacesTheCopyNextToTheOriginalWithoutOverlap()
    {
        var (_, furniture_id, _) = await CreateFurnitureWithShelfAsync();

        var result = await CreateHandler().HandleAsync(new DuplicateSpaceCommand(furniture_id, "Copia"));

        var original = await _db_context.Spaces.SingleAsync(space => space.Id == furniture_id);
        var copy = await _db_context.Spaces.SingleAsync(space => space.Id == result.Value);
        Assert.Equal(
            original.PositionX + original.Width + DuplicateSpaceHandler.duplicate_gap_centimeters,
            copy.PositionX);
        Assert.Equal(original.PositionZ, copy.PositionZ);
        Assert.Equal(original.PositionY, copy.PositionY);
    }

    [Fact]
    public async Task Duplicate_WithoutRoomToTheRight_FindsAnotherFreeSpot()
    {
        var create = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create.HandleAsync(new CreateSpaceCommand(
            SpaceType.Room, "Pieza", home_id, Width: 200, Height: 250, Depth: 300, PositionX: 0, PositionZ: 0))).Value;
        var furniture_id = (await create.HandleAsync(new CreateSpaceCommand(
            SpaceType.Furniture, "Mesa", room_id, PositionX: 100, PositionZ: 0, Width: 100, Height: 80, Depth: 100))).Value;

        var result = await CreateHandler().HandleAsync(new DuplicateSpaceCommand(furniture_id, "Mesa 2"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var copy = await _db_context.Spaces.SingleAsync(space => space.Id == result.Value);
        Assert.True(copy.PositionX + copy.Width <= 200);
        Assert.True(copy.PositionZ + copy.Depth <= 300);
        var overlaps = copy.PositionX < 200 && copy.PositionX + copy.Width > 100
            && copy.PositionZ < 100 && copy.PositionZ + copy.Depth > 0;
        Assert.False(overlaps);
    }

    [Fact]
    public async Task Duplicate_CopiesWallsAndDoorsOfARoom()
    {
        var create = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa", Width: 2000, Height: 300, Depth: 2000))).Value;
        var room_id = (await create.HandleAsync(new CreateSpaceCommand(
            SpaceType.Room, "Cocina", home_id, Width: 400, Height: 250, Depth: 300, PositionX: 0, PositionZ: 0))).Value;
        await new SaveSpaceOpeningsHandler(_db_context).HandleAsync(new SaveSpaceOpeningsCommand(
            room_id,
            [new SpaceWallInput(0, 0, 400, 0, 8, 250, [new SpaceDoorInput(100, 90, 200)])]));

        var result = await CreateHandler().HandleAsync(new DuplicateSpaceCommand(room_id, "Cocina 2"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var wall = await _db_context.SpaceWalls.SingleAsync(candidate => candidate.SpaceId == result.Value);
        Assert.Equal(400, wall.EndX);
        var door = await _db_context.SpaceDoors.SingleAsync(candidate => candidate.WallId == wall.Id);
        Assert.Equal(100, door.OffsetCentimeters);
        Assert.Equal(90, door.Width);
        var copy = await _db_context.Spaces.SingleAsync(space => space.Id == result.Value);
        Assert.True(copy.WallPerimeterInitialized);
    }

    [Fact]
    public async Task Duplicate_WithoutName_Fails()
    {
        var (_, furniture_id, _) = await CreateFurnitureWithShelfAsync();

        var result = await CreateHandler().HandleAsync(new DuplicateSpaceCommand(furniture_id, "  "));

        Assert.False(result.IsSuccess);
        Assert.Equal(SpaceErrors.NameRequired.Code, result.Error!.Code);
    }

    [Fact]
    public async Task Duplicate_UnknownSpace_FailsNotFound()
    {
        var result = await CreateHandler().HandleAsync(new DuplicateSpaceCommand(Guid.NewGuid(), "Copia"));

        Assert.False(result.IsSuccess);
        Assert.Equal(SpaceErrors.NotFound.Code, result.Error!.Code);
    }

    [Fact]
    public async Task Duplicate_Home_FailsBecauseItHasNoContainer()
    {
        var create = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;

        var result = await CreateHandler().HandleAsync(new DuplicateSpaceCommand(home_id, "Casa 2"));

        Assert.False(result.IsSuccess);
        Assert.Equal(SpaceErrors.InvalidParent.Code, result.Error!.Code);
    }

    private DuplicateSpaceHandler CreateHandler() => new(_db_context, _current_user, _clock);

    private async Task<(Guid RoomId, Guid FurnitureId, Guid ShelfId)> CreateFurnitureWithShelfAsync()
    {
        var create = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var home_id = (await create.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_id = (await create.HandleAsync(new CreateSpaceCommand(
            SpaceType.Room, "Dormitorio", home_id, Width: 500, Height: 250, Depth: 400, PositionX: 0, PositionZ: 0))).Value;
        var furniture_id = (await create.HandleAsync(new CreateSpaceCommand(
            SpaceType.Furniture,
            "Ropero",
            room_id,
            PositionX: 20,
            PositionY: 0,
            PositionZ: 30,
            Width: 80,
            Height: 200,
            Depth: 50,
            RotationYDegrees: 90,
            Color: "#AA5500"))).Value;
        var shelf_id = (await create.HandleAsync(new CreateSpaceCommand(
            SpaceType.Shelf,
            "Estante",
            furniture_id,
            PositionX: 5,
            PositionY: 100,
            PositionZ: 5,
            Width: 70,
            Height: 3,
            Depth: 40))).Value;
        return (room_id, furniture_id, shelf_id);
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
