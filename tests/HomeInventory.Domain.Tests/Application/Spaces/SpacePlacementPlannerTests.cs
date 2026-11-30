using HomeInventory.Application.Common;
using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Spaces;

public sealed class SpacePlacementPlannerTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public SpacePlacementPlannerTests()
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
        _clock = new TestClock(new DateTimeOffset(2026, 11, 16, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public void FindPlacement_KeepsFreePreferredPosition()
    {
        var placement = SpacePlacementPlanner.FindPlacement(
            150,
            20,
            100,
            80,
            300,
            250,
            [new SpacePlacementRect(0, 0, 100, 100)]);

        Assert.Equal(150, placement.X);
        Assert.Equal(20, placement.Z);
    }

    [Fact]
    public void FindPlacement_AllowsTouchingNeighbors()
    {
        var placement = SpacePlacementPlanner.FindPlacement(
            100,
            0,
            100,
            80,
            300,
            250,
            [new SpacePlacementRect(0, 0, 100, 100)]);

        Assert.Equal(100, placement.X);
        Assert.Equal(0, placement.Z);
    }

    [Fact]
    public void FindPlacement_MovesToFreeSpotWhenPreferredOverlaps()
    {
        var occupied = new SpacePlacementRect(0, 0, 100, 100);

        var placement = SpacePlacementPlanner.FindPlacement(
            10,
            10,
            100,
            80,
            300,
            250,
            [occupied]);

        Assert.False(Overlaps(placement.X, placement.Z, 100, 80, occupied));
        Assert.InRange(placement.X, 0m, 200m);
        Assert.InRange(placement.Z, 0m, 170m);
    }

    [Fact]
    public void FindPlacement_ClampsToParentBounds()
    {
        var placement = SpacePlacementPlanner.FindPlacement(
            900,
            900,
            100,
            80,
            200,
            150,
            []);

        Assert.Equal(100, placement.X);
        Assert.Equal(70, placement.Z);
    }

    [Fact]
    public void FindPlacement_ParentSmallerThanSpace_UsesOrigin()
    {
        var placement = SpacePlacementPlanner.FindPlacement(
            20,
            20,
            100,
            80,
            50,
            40,
            []);

        Assert.Equal(0, placement.X);
        Assert.Equal(0, placement.Z);
    }

    [Fact]
    public void FindPlacement_WithoutParentBounds_FindsFreeSpot()
    {
        var occupied = new SpacePlacementRect(0, 0, 100, 100);

        var placement = SpacePlacementPlanner.FindPlacement(
            0,
            0,
            100,
            80,
            null,
            null,
            [occupied]);

        Assert.False(Overlaps(placement.X, placement.Z, 100, 80, occupied));
    }

    [Fact]
    public async Task MoveSpace_NewParent_AutoPlacesInsideParentWithoutOverlap()
    {
        var home_id = await CreateHomeAsync(width: 300, depth: 250);
        var other_home_id = await CreateHomeAsync(name: "Otra casa", width: 300, depth: 250);
        var room_id = await CreateSpaceAsync(
            SpaceType.Room,
            "Cocina",
            other_home_id,
            position_x: 0,
            position_z: 0,
            width: 100,
            depth: 100);
        await CreateSpaceAsync(
            SpaceType.Room,
            "Living",
            home_id,
            position_x: 0,
            position_z: 0,
            width: 100,
            depth: 100);

        var handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await handler.HandleAsync(new MoveSpaceCommand(room_id, home_id));

        Assert.True(result.IsSuccess);
        var moved = await _db_context.Spaces.FindAsync(room_id);
        Assert.NotNull(moved);
        Assert.Equal(home_id, moved.ParentId);
        Assert.InRange(moved.PositionX, 0m, 200m);
        Assert.InRange(moved.PositionZ, 0m, 150m);
        Assert.False(Overlaps(
            moved.PositionX,
            moved.PositionZ,
            100,
            100,
            new SpacePlacementRect(0, 0, 100, 100)));
    }

    [Fact]
    public async Task MoveSpace_WithPreferredPosition_UsesIt()
    {
        var home_id = await CreateHomeAsync(width: 300, depth: 250);
        var other_home_id = await CreateHomeAsync(name: "Otra casa", width: 300, depth: 250);
        var room_id = await CreateSpaceAsync(SpaceType.Room, "Cocina", other_home_id);

        var handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await handler.HandleAsync(new MoveSpaceCommand(
            room_id,
            home_id,
            PositionX: 50,
            PositionZ: 60));

        Assert.True(result.IsSuccess);
        var moved = await _db_context.Spaces.FindAsync(room_id);
        Assert.NotNull(moved);
        Assert.Equal(50, moved.PositionX);
        Assert.Equal(60, moved.PositionZ);
    }

    [Fact]
    public async Task MoveSpace_WithOutOfBoundsPosition_ClampsToParent()
    {
        var home_id = await CreateHomeAsync(width: 300, depth: 250);
        var other_home_id = await CreateHomeAsync(name: "Otra casa", width: 300, depth: 250);
        var room_id = await CreateSpaceAsync(
            SpaceType.Room,
            "Cocina",
            other_home_id,
            width: 100,
            depth: 100);

        var handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await handler.HandleAsync(new MoveSpaceCommand(
            room_id,
            home_id,
            PositionX: 900,
            PositionZ: 900));

        Assert.True(result.IsSuccess);
        var moved = await _db_context.Spaces.FindAsync(room_id);
        Assert.NotNull(moved);
        Assert.Equal(200, moved.PositionX);
        Assert.Equal(150, moved.PositionZ);
    }

    [Fact]
    public async Task MoveSpace_PlaceAutomatically_FindsFreeSpotInSameParent()
    {
        var home_id = await CreateHomeAsync(width: 300, depth: 250);
        var first_id = await CreateSpaceAsync(
            SpaceType.Room,
            "Cocina",
            home_id,
            position_x: 0,
            position_z: 0,
            width: 100,
            depth: 100);
        var second_id = await CreateSpaceAsync(
            SpaceType.Room,
            "Living",
            home_id,
            position_x: 0,
            position_z: 0,
            width: 100,
            depth: 100);

        var handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await handler.HandleAsync(new MoveSpaceCommand(
            second_id,
            home_id,
            PlaceAutomatically: true));

        Assert.True(result.IsSuccess);
        var first = await _db_context.Spaces.FindAsync(first_id);
        var second = await _db_context.Spaces.FindAsync(second_id);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.False(Overlaps(
            second.PositionX,
            second.PositionZ,
            second.Width,
            second.Depth,
            new SpacePlacementRect(first.PositionX, first.PositionZ, first.Width, first.Depth)));
    }

    [Fact]
    public async Task MoveSpace_ParentChange_KeepsChildrenLocalPositions()
    {
        var home_id = await CreateHomeAsync(width: 300, depth: 250);
        var other_home_id = await CreateHomeAsync(name: "Otra casa", width: 300, depth: 250);
        var room_id = await CreateSpaceAsync(SpaceType.Room, "Cocina", other_home_id);
        var furniture_id = await CreateSpaceAsync(
            SpaceType.Furniture,
            "Alacena",
            room_id,
            position_x: 10,
            position_z: 20);

        var handler = new MoveSpaceHandler(_db_context, _clock);
        var result = await handler.HandleAsync(new MoveSpaceCommand(room_id, home_id));

        Assert.True(result.IsSuccess);
        var furniture = await _db_context.Spaces.FindAsync(furniture_id);
        Assert.NotNull(furniture);
        Assert.Equal(room_id, furniture.ParentId);
        Assert.Equal(10, furniture.PositionX);
        Assert.Equal(20, furniture.PositionZ);
    }

    private async Task<Guid> CreateHomeAsync(
        string name = "Casa",
        decimal width = 100,
        decimal depth = 100)
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new CreateSpaceCommand(
            SpaceType.Home,
            name,
            Width: width,
            Depth: depth));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private async Task<Guid> CreateSpaceAsync(
        SpaceType type,
        string name,
        Guid parent_id,
        decimal position_x = 0,
        decimal position_z = 0,
        decimal width = 100,
        decimal depth = 100)
    {
        var handler = new CreateSpaceHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new CreateSpaceCommand(
            type,
            name,
            parent_id,
            PositionX: position_x,
            PositionZ: position_z,
            Width: width,
            Depth: depth));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private static bool Overlaps(
        decimal x,
        decimal z,
        decimal width,
        decimal depth,
        SpacePlacementRect other) =>
        x < other.X + other.Width
        && x + width > other.X
        && z < other.Z + other.Depth
        && z + depth > other.Z;

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; }
    }
}
