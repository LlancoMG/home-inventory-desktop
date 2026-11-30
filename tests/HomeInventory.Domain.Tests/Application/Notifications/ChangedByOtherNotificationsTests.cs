using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Application.Notifications;
using HomeInventory.Application.Stock;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Notifications;

public sealed class ChangedByOtherNotificationsTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private Guid _actor_id;
    private Guid _other_user_id;
    private CurrentUser _current_user = null!;

    public ChangedByOtherNotificationsTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();

        _clock = new TestClock(new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task NotifyItemChanged_CreatesAnInfoNotificationForEachOtherMember()
    {
        await SeedTwoUsersAsync();
        var third_user_id = await SeedUserAsync("carla", "Carla");
        var item_id = await CreateItemAsync("Leche", quantity: 0);

        var created = await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context,
            _current_user,
            _clock,
            item_id,
            ItemChangeAction.Moved);
        await _db_context.SaveChangesAsync();

        Assert.Equal(2, created);
        var notifications = await _db_context.Notifications.AsNoTracking().ToListAsync();
        Assert.Equal(2, notifications.Count);
        Assert.All(notifications, notification =>
        {
            Assert.Equal(NotificationType.ChangedByOther, notification.Type);
            Assert.Equal(NotificationSeverity.Info, notification.Severity);
            Assert.Equal("Cambio de otro usuario", notification.Title);
            Assert.Equal(item_id, notification.EntityId);
            Assert.Contains("Ana movió de espacio «Leche»", notification.Message, StringComparison.Ordinal);
        });
        Assert.DoesNotContain(notifications, notification => notification.UserId == _actor_id);
        Assert.Contains(notifications, notification => notification.UserId == _other_user_id);
        Assert.Contains(notifications, notification => notification.UserId == third_user_id);
    }

    [Fact]
    public async Task NotifyItemChanged_TwiceSameDay_CreatesOnlyOneNotificationPerRecipient()
    {
        await SeedTwoUsersAsync();
        var item_id = await CreateItemAsync("Leche", quantity: 0);

        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context, _current_user, _clock, item_id, ItemChangeAction.StockAdded);
        await _db_context.SaveChangesAsync();
        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context, _current_user, _clock, item_id, ItemChangeAction.StockRemoved);
        await _db_context.SaveChangesAsync();

        var notification = Assert.Single(await _db_context.Notifications.AsNoTracking().ToListAsync());
        Assert.Contains("agregó stock de", notification.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NotifyItemChanged_OnAnotherDay_CreatesANewNotification()
    {
        await SeedTwoUsersAsync();
        var item_id = await CreateItemAsync("Leche", quantity: 0);

        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context, _current_user, _clock, item_id, ItemChangeAction.StockAdded);
        await _db_context.SaveChangesAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(1);
        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context, _current_user, _clock, item_id, ItemChangeAction.StockRemoved);
        await _db_context.SaveChangesAsync();

        Assert.Equal(2, await _db_context.Notifications.CountAsync());
    }

    [Fact]
    public async Task NotifyItemChanged_WithoutOtherMembers_CreatesNothing()
    {
        await SeedActorAsync();
        var item_id = await CreateItemAsync("Leche", quantity: 0);

        var created = await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context, _current_user, _clock, item_id, ItemChangeAction.Moved);
        await _db_context.SaveChangesAsync();

        Assert.Equal(0, created);
        Assert.Empty(await _db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task NotifyItemChanged_WithoutAuthenticatedUser_CreatesNothing()
    {
        await SeedUserAsync("beto", "Beto");
        var item_id = await CreateItemAsync("Leche", quantity: 0);
        var anonymous = new CurrentUser(Guid.Empty, _household_id);

        var created = await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context, anonymous, _clock, item_id, ItemChangeAction.Moved);
        await _db_context.SaveChangesAsync();

        Assert.Equal(0, created);
        Assert.Empty(await _db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task NotifyItemChanged_WithoutActorAccount_UsesTheGenericName()
    {
        await SeedUserAsync("beto", "Beto");
        var item_id = await CreateItemAsync("Leche", quantity: 0);
        _current_user = new CurrentUser(Guid.NewGuid(), _household_id);
        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context, _current_user, _clock, item_id, ItemChangeAction.Deleted);
        await _db_context.SaveChangesAsync();

        var notification = Assert.Single(await _db_context.Notifications.AsNoTracking().ToListAsync());
        Assert.Contains("Otro usuario eliminó «Leche»", notification.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NotifyItemChanged_DeletedItem_StillUsesTheStoredName()
    {
        await SeedTwoUsersAsync();
        var item_id = await CreateItemAsync("Leche", quantity: 0);
        var item = await _db_context.Items.SingleAsync(stored => stored.Id == item_id);
        item.Delete(_clock.UtcNow);
        await _db_context.SaveChangesAsync();

        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context, _current_user, _clock, item_id, ItemChangeAction.Deleted);
        await _db_context.SaveChangesAsync();

        var notification = Assert.Single(await _db_context.Notifications.AsNoTracking().ToListAsync());
        Assert.Contains("«Leche»", notification.Message, StringComparison.Ordinal);
    }

    // --- Integración con las mutaciones ---

    [Fact]
    public async Task MoveItem_NotifiesTheOtherMembers()
    {
        await SeedTwoUsersAsync();
        var home_id = await CreateSpaceAsync(SpaceType.Home, "Casa", null);
        var kitchen_id = await CreateSpaceAsync(SpaceType.Room, "Cocina", home_id);
        var pantry_id = await CreateSpaceAsync(SpaceType.Room, "Despensa", home_id);
        var item_id = await CreateItemAsync("Arroz", quantity: 5, space_id: kitchen_id);

        var result = await new MoveItemHandler(_db_context, _current_user, _clock)
            .HandleAsync(new MoveItemCommand(item_id, pantry_id));

        Assert.True(result.IsSuccess);
        await AssertNotificationAsync(item_id, "movió de espacio");
    }

    [Fact]
    public async Task MoveItem_AlreadyInDestination_DoesNotNotify()
    {
        await SeedTwoUsersAsync();
        var home_id = await CreateSpaceAsync(SpaceType.Home, "Casa", null);
        var kitchen_id = await CreateSpaceAsync(SpaceType.Room, "Cocina", home_id);
        var item_id = await CreateItemAsync("Arroz", quantity: 5, space_id: kitchen_id);

        var result = await new MoveItemHandler(_db_context, _current_user, _clock)
            .HandleAsync(new MoveItemCommand(item_id, kitchen_id));

        Assert.True(result.IsSuccess);
        Assert.Empty(await _db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task AddStock_NotifiesTheOtherMembers()
    {
        await SeedTwoUsersAsync();
        var space_id = await CreateSpaceAsync(SpaceType.Home, "Casa", null);
        var item_id = await CreateItemAsync("Arroz", quantity: 0, space_id: space_id);

        var result = await new AddStockHandler(_db_context, _current_user, _clock)
            .HandleAsync(new AddStockCommand(item_id, space_id, 2));

        Assert.True(result.IsSuccess);
        await AssertNotificationAsync(item_id, "agregó stock de");
    }

    [Fact]
    public async Task RemoveStock_NotifiesTheOtherMembers()
    {
        await SeedTwoUsersAsync();
        var space_id = await CreateSpaceAsync(SpaceType.Home, "Casa", null);
        var item_id = await CreateItemAsync("Arroz", quantity: 5, space_id: space_id);
        var lot_id = await _db_context.StockLots
            .Where(lot => lot.ItemId == item_id)
            .Select(lot => lot.Id)
            .SingleAsync();

        var result = await new RemoveStockHandler(_db_context, _current_user, _clock)
            .HandleAsync(new RemoveStockCommand(lot_id, 2));

        Assert.True(result.IsSuccess);
        await AssertNotificationAsync(item_id, "retiró stock de");
    }

    [Fact]
    public async Task AdjustStock_NotifiesTheOtherMembers()
    {
        await SeedTwoUsersAsync();
        var space_id = await CreateSpaceAsync(SpaceType.Home, "Casa", null);
        var item_id = await CreateItemAsync("Arroz", quantity: 5, space_id: space_id);
        var lot_id = await _db_context.StockLots
            .Where(lot => lot.ItemId == item_id)
            .Select(lot => lot.Id)
            .SingleAsync();

        var result = await new AdjustStockHandler(_db_context, _current_user, _clock)
            .HandleAsync(new AdjustStockCommand(lot_id, 3));

        Assert.True(result.IsSuccess);
        await AssertNotificationAsync(item_id, "ajustó la cantidad de");
    }

    [Fact]
    public async Task TransferLot_NotifiesTheOtherMembers()
    {
        await SeedTwoUsersAsync();
        var home_id = await CreateSpaceAsync(SpaceType.Home, "Casa", null);
        var kitchen_id = await CreateSpaceAsync(SpaceType.Room, "Cocina", home_id);
        var pantry_id = await CreateSpaceAsync(SpaceType.Room, "Despensa", home_id);
        var item_id = await CreateItemAsync("Arroz", quantity: 5, space_id: kitchen_id);
        var lot_id = await _db_context.StockLots
            .Where(lot => lot.ItemId == item_id)
            .Select(lot => lot.Id)
            .SingleAsync();

        var result = await new TransferLotHandler(_db_context, _current_user, _clock)
            .HandleAsync(new TransferLotCommand(lot_id, pantry_id, 2));

        Assert.True(result.IsSuccess);
        await AssertNotificationAsync(item_id, "transfirió stock de");
    }

    [Fact]
    public async Task DeleteItem_NotifiesTheOtherMembers()
    {
        await SeedTwoUsersAsync();
        var space_id = await CreateSpaceAsync(SpaceType.Home, "Casa", null);
        var item_id = await CreateItemAsync("Arroz", quantity: 0, space_id: space_id);

        var result = await new DeleteItemHandler(_db_context, _current_user, _clock)
            .HandleAsync(new DeleteItemCommand(item_id));

        Assert.True(result.IsSuccess);
        await AssertNotificationAsync(item_id, "eliminó");
    }

    private async Task AssertNotificationAsync(Guid item_id, string expected_action)
    {
        var notification = Assert.Single(await _db_context.Notifications.AsNoTracking().ToListAsync());
        Assert.Equal(NotificationType.ChangedByOther, notification.Type);
        Assert.Equal(_other_user_id, notification.UserId);
        Assert.Equal(item_id, notification.EntityId);
        Assert.Contains($"Ana {expected_action} «Arroz»", notification.Message, StringComparison.Ordinal);
    }

    private async Task SeedTwoUsersAsync()
    {
        await SeedActorAsync();
        _other_user_id = await SeedUserAsync("beto", "Beto");
    }

    private async Task SeedActorAsync()
    {
        _actor_id = await SeedUserAsync("ana", "Ana");
        _current_user = new CurrentUser(_actor_id, _household_id);
    }

    private async Task<Guid> SeedUserAsync(string username, string display_name)
    {
        var account = UserAccount.Create(
            _household_id,
            username,
            display_name,
            "hash",
            _clock.UtcNow).Value!;
        await _db_context.UserAccounts.AddAsync(account);
        await _db_context.SaveChangesAsync();
        return account.Id;
    }

    private async Task<Guid> CreateSpaceAsync(SpaceType type, string name, Guid? parent_id)
    {
        SpaceType? parent_type = null;
        if (parent_id is Guid parent_guid)
        {
            parent_type = await _db_context.Spaces
                .Where(space => space.Id == parent_guid)
                .Select(space => space.Type)
                .SingleAsync();
        }

        var space = Space.Create(_household_id, type, name, parent_type, parent_id).Value!;
        await _db_context.Spaces.AddAsync(space);
        await _db_context.SaveChangesAsync();
        return space.Id;
    }

    private async Task<Guid> CreateItemAsync(
        string name,
        decimal quantity,
        string category_name = "Comida",
        Guid? space_id = null)
    {
        var space = space_id ?? await CreateSpaceAsync(SpaceType.Home, "Casa", null);
        var category = Category.Create(_household_id, category_name, "box", "#4F8CFF", false, 14).Value!;
        await _db_context.Categories.AddAsync(category);
        await _db_context.SaveChangesAsync();

        var creation = Item.Create(
            _household_id,
            category.Id,
            name,
            string.Empty,
            UnitOfMeasure.Unit,
            0,
            space,
            quantity,
            null,
            null,
            null,
            null).Value!;
        await _db_context.Items.AddAsync(creation.Item);
        await _db_context.StockLots.AddAsync(creation.FirstLot);
        await _db_context.SaveChangesAsync();
        return creation.Item.Id;
    }

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; set; }
    }
}
