using HomeInventory.Application.Common;
using HomeInventory.Application.Stock;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Stock;

public sealed class StockUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public StockUseCasesTests()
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

    // --- CU-30: AddStock ---

    [Fact]
    public async Task AddStock_NewLot_Success()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 0);

        var handler = new AddStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new AddStockCommand(item_id, space_id, 5, new DateOnly(2027, 6, 1)));

        Assert.True(result.IsSuccess);
        var lot = await _db_context.StockLots.FindAsync(result.Value);
        Assert.NotNull(lot);
        Assert.Equal(5, lot.Quantity);
        Assert.Equal(new DateOnly(2027, 6, 1), lot.ExpiryDate);

        var movement = await _db_context.StockMovements.FirstOrDefaultAsync(m => m.LotId == result.Value);
        Assert.NotNull(movement);
        Assert.Equal(StockMovementType.In, movement.Type);
        Assert.Equal(5, movement.Quantity);
    }

    [Fact]
    public async Task AddStock_ExistingLot_IncreasesQuantity()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5, new DateOnly(2027, 6, 1));

        var handler = new AddStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new AddStockCommand(item_id, space_id, 3, new DateOnly(2027, 6, 1)));

        Assert.True(result.IsSuccess);
        var lot = await _db_context.StockLots.FindAsync(result.Value);
        Assert.NotNull(lot);
        Assert.Equal(8, lot.Quantity);
    }

    [Fact]
    public async Task AddStock_InvalidQuantity_Fails()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 0);

        var handler = new AddStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new AddStockCommand(item_id, space_id, -1));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.InvalidQuantity", result.Error!.Code);
    }

    [Fact]
    public async Task AddStock_ItemNotFound_Fails()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");

        var handler = new AddStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new AddStockCommand(Guid.NewGuid(), space_id, 5));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.ItemNotFound", result.Error!.Code);
    }

    // --- CU-31: RemoveStock ---

    [Fact]
    public async Task RemoveStock_ValidQuantity_Success()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 10);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new RemoveStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new RemoveStockCommand(lot_id, 3, "Consumo"));

        Assert.True(result.IsSuccess);
        var lot = await _db_context.StockLots.FindAsync(lot_id);
        Assert.NotNull(lot);
        Assert.Equal(7, lot.Quantity);

        var movement = await _db_context.StockMovements.FirstOrDefaultAsync(m => m.LotId == lot_id && m.Type == StockMovementType.Out);
        Assert.NotNull(movement);
        Assert.Equal(3, movement.Quantity);
        Assert.Equal("Consumo", movement.Reason);
    }

    [Fact]
    public async Task RemoveStock_ExceedsQuantity_Fails()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new RemoveStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new RemoveStockCommand(lot_id, 10));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.InsufficientQuantity", result.Error!.Code);
    }

    [Fact]
    public async Task RemoveStock_LotNotFound_Fails()
    {
        var handler = new RemoveStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new RemoveStockCommand(Guid.NewGuid(), 1));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.LotNotFound", result.Error!.Code);
    }

    // --- T-3.11: DeleteLot ---

    [Fact]
    public async Task DeleteLot_WithStock_RegistersOutMovementAndHidesLot()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 6);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new DeleteLotHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new DeleteLotCommand(lot_id, "Se rompió"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.False(await _db_context.StockLots.AnyAsync(l => l.Id == lot_id));

        var deleted_lot = await _db_context.StockLots
            .IgnoreQueryFilters()
            .SingleAsync(l => l.Id == lot_id);
        Assert.Equal(0, deleted_lot.Quantity);
        Assert.Equal(StockLotStatus.Depleted, deleted_lot.Status);
        Assert.Equal(_clock.UtcNow, deleted_lot.DeletedAtUtc);

        var movement = await _db_context.StockMovements
            .SingleAsync(m => m.LotId == lot_id && m.Type == StockMovementType.Out);
        Assert.Equal(6, movement.Quantity);
        Assert.Equal("Se rompió", movement.Reason);
        Assert.Equal(space_id, movement.FromSpaceId);
    }

    [Fact]
    public async Task DeleteLot_WithoutReason_UsesDefaultReason()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 2);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new DeleteLotHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new DeleteLotCommand(lot_id));

        Assert.True(result.IsSuccess);
        var movement = await _db_context.StockMovements
            .SingleAsync(m => m.LotId == lot_id && m.Type == StockMovementType.Out);
        Assert.Equal("Lote eliminado", movement.Reason);
    }

    [Fact]
    public async Task DeleteLot_EmptyLot_DeletesWithoutMovement()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 0);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new DeleteLotHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new DeleteLotCommand(lot_id));

        Assert.True(result.IsSuccess);
        Assert.False(await _db_context.StockLots.AnyAsync(l => l.Id == lot_id));
        Assert.False(await _db_context.StockMovements.AnyAsync(m => m.LotId == lot_id && m.Type == StockMovementType.Out));
    }

    [Fact]
    public async Task DeleteLot_KeepsOtherLotsOfTheItem()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 4, new DateOnly(2027, 1, 1));
        var first_lot_id = await GetFirstLotId(item_id);
        var add_result = await new AddStockHandler(_db_context, _current_user, _clock)
            .HandleAsync(new AddStockCommand(item_id, space_id, 3, new DateOnly(2027, 6, 1)));

        var handler = new DeleteLotHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new DeleteLotCommand(first_lot_id));

        Assert.True(result.IsSuccess);
        var remaining_lots = await _db_context.StockLots.Where(l => l.ItemId == item_id).ToListAsync();
        var remaining_lot = Assert.Single(remaining_lots);
        Assert.Equal(add_result.Value, remaining_lot.Id);
        Assert.Equal(3, remaining_lot.Quantity);
    }

    [Fact]
    public async Task DeleteLot_LotNotFound_Fails()
    {
        var handler = new DeleteLotHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new DeleteLotCommand(Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.LotNotFound", result.Error!.Code);
    }

    [Fact]
    public async Task DeleteLot_AlreadyDeleted_FailsNotFound()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 1);
        var lot_id = await GetFirstLotId(item_id);
        var handler = new DeleteLotHandler(_db_context, _current_user, _clock);
        await handler.HandleAsync(new DeleteLotCommand(lot_id));

        var result = await handler.HandleAsync(new DeleteLotCommand(lot_id));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.LotNotFound", result.Error!.Code);
    }

    // --- CU-32: AdjustStock ---

    [Fact]
    public async Task AdjustStock_Increase_Success()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new AdjustStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new AdjustStockCommand(lot_id, 10, "Corrección"));

        Assert.True(result.IsSuccess);
        var lot = await _db_context.StockLots.FindAsync(lot_id);
        Assert.NotNull(lot);
        Assert.Equal(10, lot.Quantity);

        var movement = await _db_context.StockMovements.FirstOrDefaultAsync(m => m.LotId == lot_id && m.Type == StockMovementType.Adjustment);
        Assert.NotNull(movement);
        Assert.Equal(5, movement.Quantity);
    }

    [Fact]
    public async Task AdjustStock_Decrease_Success()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 10);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new AdjustStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new AdjustStockCommand(lot_id, 3));

        Assert.True(result.IsSuccess);
        var lot = await _db_context.StockLots.FindAsync(lot_id);
        Assert.NotNull(lot);
        Assert.Equal(3, lot.Quantity);
    }

    [Fact]
    public async Task AdjustStock_NegativeQuantity_Fails()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new AdjustStockHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new AdjustStockCommand(lot_id, -1));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.InvalidQuantity", result.Error!.Code);
    }

    // --- CU-33: TransferLot ---

    [Fact]
    public async Task TransferLot_ValidQuantity_Success()
    {
        var home_id = await CreateSpace(SpaceType.Home, "Casa");
        var room1_id = await CreateSpace(SpaceType.Room, "Cocina", home_id);
        var room2_id = await CreateSpace(SpaceType.Room, "Despensa", home_id);
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", room1_id, 10);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new TransferLotHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new TransferLotCommand(lot_id, room2_id, 4));

        Assert.True(result.IsSuccess);

        var source_lot = await _db_context.StockLots.FindAsync(lot_id);
        Assert.NotNull(source_lot);
        Assert.Equal(6, source_lot.Quantity);

        var destination_lot = await _db_context.StockLots.FirstOrDefaultAsync(l => l.SpaceId == room2_id && l.ItemId == item_id);
        Assert.NotNull(destination_lot);
        Assert.Equal(4, destination_lot.Quantity);

        var movement = await _db_context.StockMovements.FirstOrDefaultAsync(m => m.Type == StockMovementType.Transfer && m.LotId == lot_id);
        Assert.NotNull(movement);
        Assert.Equal(4, movement.Quantity);
        Assert.Equal(room1_id, movement.FromSpaceId);
        Assert.Equal(room2_id, movement.ToSpaceId);
    }

    [Fact]
    public async Task TransferLot_SameSpace_Fails()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 10);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new TransferLotHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new TransferLotCommand(lot_id, space_id, 5));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.InvalidDestination", result.Error!.Code);
    }

    [Fact]
    public async Task TransferLot_ExceedsQuantity_Fails()
    {
        var home_id = await CreateSpace(SpaceType.Home, "Casa");
        var room1_id = await CreateSpace(SpaceType.Room, "Cocina", home_id);
        var room2_id = await CreateSpace(SpaceType.Room, "Despensa", home_id);
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", room1_id, 5);
        var lot_id = await GetFirstLotId(item_id);

        var handler = new TransferLotHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new TransferLotCommand(lot_id, room2_id, 10));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.InvalidTransfer", result.Error!.Code);
    }

    // --- CU-34: MoveItem ---

    [Fact]
    public async Task MoveItem_AllLots_Success()
    {
        var home_id = await CreateSpace(SpaceType.Home, "Casa");
        var room1_id = await CreateSpace(SpaceType.Room, "Cocina", home_id);
        var room2_id = await CreateSpace(SpaceType.Room, "Despensa", home_id);
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", room1_id, 10);

        var handler = new MoveItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new MoveItemCommand(item_id, room2_id));

        Assert.True(result.IsSuccess);

        var active_lots = await _db_context.StockLots.Where(l => l.ItemId == item_id && l.Status == StockLotStatus.Active).ToListAsync();
        Assert.All(active_lots, lot => Assert.Equal(room2_id, lot.SpaceId));
    }

    [Fact]
    public async Task MoveItem_NoLots_Fails()
    {
        var home_id = await CreateSpace(SpaceType.Home, "Casa");
        var room1_id = await CreateSpace(SpaceType.Room, "Cocina", home_id);
        var room2_id = await CreateSpace(SpaceType.Room, "Despensa", home_id);
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", room1_id, 0);

        var handler = new MoveItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new MoveItemCommand(item_id, room2_id));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.ItemNotFound", result.Error!.Code);
    }

    // --- CU-35: GetMovementHistory ---

    [Fact]
    public async Task GetMovementHistory_ReturnsAllMovements()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 10);

        var add_handler = new AddStockHandler(_db_context, _current_user, _clock);
        await add_handler.HandleAsync(new AddStockCommand(item_id, space_id, 5));

        var lot_id = await GetFirstLotId(item_id);
        var remove_handler = new RemoveStockHandler(_db_context, _current_user, _clock);
        await remove_handler.HandleAsync(new RemoveStockCommand(lot_id, 3));

        var handler = new GetMovementHistoryHandler(_db_context);
        var result = await handler.HandleAsync(new GetMovementHistoryQuery(item_id));

        Assert.True(result.IsSuccess);
        var history = result.Value!;
        Assert.Equal(item_id, history.ItemId);
        Assert.Equal("Arroz", history.ItemName);
        Assert.True(history.Movements.Count >= 2);
    }

    [Fact]
    public async Task GetMovementHistory_ItemNotFound_Fails()
    {
        var handler = new GetMovementHistoryHandler(_db_context);
        var result = await handler.HandleAsync(new GetMovementHistoryQuery(Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.ItemNotFound", result.Error!.Code);
    }

    // --- Helpers ---

    private async Task<Guid> CreateSpace(SpaceType type, string name, Guid? parent_id = null)
    {
        SpaceType? parent_type = null;
        if (parent_id is Guid parent_guid)
        {
            var parent = await _db_context.Spaces.FirstOrDefaultAsync(s => s.Id == parent_guid);
            parent_type = parent?.Type;
        }

        var result = Space.Create(_household_id, type, name, parent_type, parent_id);
        var space = result.Value!;
        await _db_context.Spaces.AddAsync(space);
        await _db_context.SaveChangesAsync();
        return space.Id;
    }

    private async Task<Guid> CreateCategory(string name)
    {
        var result = Category.Create(_household_id, name, "box", "#4F8CFF", false, 14);
        var category = result.Value!;
        await _db_context.Categories.AddAsync(category);
        await _db_context.SaveChangesAsync();
        return category.Id;
    }

    private async Task<Guid> CreateItem(Guid category_id, string name, Guid space_id, decimal quantity, DateOnly? expiry_date = null)
    {
        var creation = Item.Create(_household_id, category_id, name, string.Empty, UnitOfMeasure.Unit, 0, space_id, quantity, expiry_date, null, null, null);
        var item_creation = creation.Value!;
        await _db_context.Items.AddAsync(item_creation.Item);
        await _db_context.StockLots.AddAsync(item_creation.FirstLot);
        await _db_context.SaveChangesAsync();
        return item_creation.Item.Id;
    }

    private async Task<Guid> GetFirstLotId(Guid item_id)
    {
        var lot = await _db_context.StockLots.FirstAsync(l => l.ItemId == item_id);
        return lot.Id;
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
