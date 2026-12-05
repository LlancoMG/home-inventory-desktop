using HomeInventory.Application.Common;
using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Spaces;

public sealed class SpaceOpeningsUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public SpaceOpeningsUseCasesTests()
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
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task SaveOpenings_WithWallsAndDoors_PersistsTheWholeSet()
    {
        var space_id = await CreateRoomAsync();
        var handler = new SaveSpaceOpeningsHandler(_db_context);

        var result = await handler.HandleAsync(new SaveSpaceOpeningsCommand(
            space_id,
            [
                new SpaceWallInput(0, 0, 400, 0, 8, 250, [new SpaceDoorInput(100, 90, 200)]),
                new SpaceWallInput(0, 0, 0, 300, 8, 250)
            ]));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var walls = await _db_context.SpaceWalls
            .Where(wall => wall.SpaceId == space_id)
            .OrderBy(wall => wall.SortOrder)
            .ToListAsync();
        Assert.Equal(2, walls.Count);
        Assert.Equal(400, walls[0].LengthCentimeters);

        var doors = await _db_context.SpaceDoors.ToListAsync();
        var door = Assert.Single(doors);
        Assert.Equal(walls[0].Id, door.WallId);
        Assert.Equal(100, door.OffsetCentimeters);
        Assert.Equal(90, door.Width);
        Assert.Equal(200, door.Height);
    }

    [Fact]
    public async Task SaveOpenings_ReplacesThePreviousSet()
    {
        var space_id = await CreateRoomAsync();
        var handler = new SaveSpaceOpeningsHandler(_db_context);
        await handler.HandleAsync(new SaveSpaceOpeningsCommand(
            space_id,
            [new SpaceWallInput(0, 0, 400, 0, 8, 250, [new SpaceDoorInput(10, 90, 200)])]));

        var result = await handler.HandleAsync(new SaveSpaceOpeningsCommand(
            space_id,
            [new SpaceWallInput(0, 0, 0, 300, 10, 260)]));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var wall = Assert.Single(_db_context.SpaceWalls.Where(item => item.SpaceId == space_id));
        Assert.Equal(300, wall.LengthCentimeters);
        Assert.Empty(_db_context.SpaceDoors);
    }

    [Fact]
    public async Task SaveOpenings_WithNoWalls_ClearsTheSet()
    {
        var space_id = await CreateRoomAsync();
        var handler = new SaveSpaceOpeningsHandler(_db_context);
        await handler.HandleAsync(new SaveSpaceOpeningsCommand(
            space_id,
            [new SpaceWallInput(0, 0, 400, 0, 8, 250)]));

        var result = await handler.HandleAsync(new SaveSpaceOpeningsCommand(space_id, []));

        Assert.True(result.IsSuccess);
        Assert.Empty(_db_context.SpaceWalls);
        var reloaded = await new GetSpaceOpeningsHandler(_db_context)
            .HandleAsync(new GetSpaceOpeningsQuery(space_id));
        Assert.True(reloaded.IsSuccess);
        Assert.Empty(reloaded.Value!);
    }

    [Fact]
    public async Task SaveOpenings_WithDoorOutsideTheWall_FailsAndKeepsThePreviousSet()
    {
        var space_id = await CreateRoomAsync();
        var handler = new SaveSpaceOpeningsHandler(_db_context);
        await handler.HandleAsync(new SaveSpaceOpeningsCommand(
            space_id,
            [new SpaceWallInput(0, 0, 400, 0, 8, 250)]));

        var result = await handler.HandleAsync(new SaveSpaceOpeningsCommand(
            space_id,
            [new SpaceWallInput(0, 0, 400, 0, 8, 250, [new SpaceDoorInput(380, 90, 200)])]));

        Assert.False(result.IsSuccess);
        Assert.Equal("SpaceDoor.OutsideWall", result.Error!.Code);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        var wall = Assert.Single(_db_context.SpaceWalls);
        Assert.Equal(400, wall.LengthCentimeters);
        Assert.Empty(_db_context.SpaceDoors);
    }

    [Fact]
    public async Task SaveOpenings_WithAnInvalidWall_FailsValidation()
    {
        var space_id = await CreateRoomAsync();
        var handler = new SaveSpaceOpeningsHandler(_db_context);

        var result = await handler.HandleAsync(new SaveSpaceOpeningsCommand(
            space_id,
            [new SpaceWallInput(0, 0, 0, 0, 8, 250)]));

        Assert.False(result.IsSuccess);
        Assert.Equal("SpaceWall.InvalidLength", result.Error!.Code);
        Assert.Equal(4, await _db_context.SpaceWalls.CountAsync(wall => wall.SpaceId == space_id));
    }

    [Fact]
    public async Task SaveOpenings_WithMissingSpace_ReturnsNotFound()
    {
        var handler = new SaveSpaceOpeningsHandler(_db_context);

        var result = await handler.HandleAsync(new SaveSpaceOpeningsCommand(
            Guid.NewGuid(),
            [new SpaceWallInput(0, 0, 400, 0, 8, 250)]));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task GetOpenings_ReturnsWallsOrderedWithTheirDoors()
    {
        var space_id = await CreateRoomAsync();
        await new SaveSpaceOpeningsHandler(_db_context).HandleAsync(new SaveSpaceOpeningsCommand(
            space_id,
            [
                new SpaceWallInput(0, 0, 400, 0, 8, 250, [
                    new SpaceDoorInput(200, 90, 200),
                    new SpaceDoorInput(50, 80, 190)
                ]),
                new SpaceWallInput(0, 0, 0, 300, 8, 250)
            ]));

        var result = await new GetSpaceOpeningsHandler(_db_context)
            .HandleAsync(new GetSpaceOpeningsQuery(space_id));

        Assert.True(result.IsSuccess);
        var walls = result.Value!;
        Assert.Equal(2, walls.Count);
        Assert.Equal(400, SpaceOpeningRules.CalculateLength(
            walls[0].StartX,
            walls[0].StartZ,
            walls[0].EndX,
            walls[0].EndZ));
        Assert.Equal(new decimal[] { 50, 200 }, walls[0].Doors.Select(door => door.OffsetCentimeters));
    }

    [Fact]
    public async Task GetOpenings_WithMissingSpace_ReturnsNotFound()
    {
        var result = await new GetSpaceOpeningsHandler(_db_context)
            .HandleAsync(new GetSpaceOpeningsQuery(Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Space.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task GetSpaceLayout_IncludesTheWallsOfEachSpace()
    {
        var space_id = await CreateRoomAsync();
        await new SaveSpaceOpeningsHandler(_db_context).HandleAsync(new SaveSpaceOpeningsCommand(
            space_id,
            [new SpaceWallInput(0, 0, 400, 0, 8, 250, [new SpaceDoorInput(20, 90, 200)])]));

        var result = await new GetSpaceLayoutHandler(_db_context, new SpaceLayoutService())
            .HandleAsync(new GetSpaceLayoutQuery(space_id));

        Assert.True(result.IsSuccess);
        var room = Assert.Single(result.Value!);
        var wall = Assert.Single(room.Walls);
        var door = Assert.Single(wall.Doors);
        Assert.Equal(20, door.OffsetCentimeters);
    }

    private async Task<Guid> CreateRoomAsync()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 11, 18, 12, 0, 0, TimeSpan.Zero));
        var handler = new CreateSpaceHandler(_db_context, _current_user, clock);
        var home_id = (await handler.HandleAsync(new CreateSpaceCommand(SpaceType.Home, "Casa"))).Value;
        var room_result = await handler.HandleAsync(new CreateSpaceCommand(
            SpaceType.Room,
            "Sala",
            home_id,
            Width: 400,
            Height: 250,
            Depth: 300));

        Assert.True(room_result.IsSuccess, room_result.Error?.Message);
        return room_result.Value;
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
