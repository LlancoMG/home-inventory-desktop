using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Items;

public sealed class ItemUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public ItemUseCasesTests()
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

    // --- CU-20: CreateItem ---

    [Fact]
    public async Task CreateItem_ValidData_Success()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");

        var handler = new CreateItemHandler(_db_context, _current_user, _clock);
        var command = new CreateItemCommand(
            category_id,
            "Arroz",
            "Bolsa 1kg",
            UnitOfMeasure.Kilogram,
            2,
            space_id,
            5,
            new DateOnly(2027, 6, 1),
            "779123",
            "Marca X");

        var result = await handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);

        var item = await _db_context.Items.FindAsync(result.Value);
        Assert.NotNull(item);
        Assert.Equal("Arroz", item.Name);
        Assert.Equal("Bolsa 1kg", item.Description);
        Assert.Equal(UnitOfMeasure.Kilogram, item.Unit);
        Assert.Equal(2, item.MinimumStock);
        Assert.Equal("779123", item.Barcode);
        Assert.Equal("Marca X", item.Brand);

        var lot = await _db_context.StockLots.FirstOrDefaultAsync(l => l.ItemId == result.Value);
        Assert.NotNull(lot);
        Assert.Equal(space_id, lot.SpaceId);
        Assert.Equal(5, lot.Quantity);
        Assert.Equal(new DateOnly(2027, 6, 1), lot.ExpiryDate);
    }

    [Fact]
    public async Task CreateItem_EmptyName_FailsNameRequired()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");

        var handler = new CreateItemHandler(_db_context, _current_user, _clock);
        var command = new CreateItemCommand(category_id, "  ", string.Empty, UnitOfMeasure.Unit, 0, space_id, 1);

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.NameRequired", result.Error!.Code);
    }

    [Fact]
    public async Task CreateItem_CategoryNotFound_FailsCategoryNotFound()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");

        var handler = new CreateItemHandler(_db_context, _current_user, _clock);
        var command = new CreateItemCommand(Guid.NewGuid(), "Arroz", string.Empty, UnitOfMeasure.Unit, 0, space_id, 1);

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.CategoryNotFound", result.Error!.Code);
    }

    [Fact]
    public async Task CreateItem_FirstSpaceNotFound_FailsFirstSpaceNotFound()
    {
        var category_id = await CreateCategory("Comida");

        var handler = new CreateItemHandler(_db_context, _current_user, _clock);
        var command = new CreateItemCommand(category_id, "Arroz", string.Empty, UnitOfMeasure.Unit, 0, Guid.NewGuid(), 1);

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.FirstSpaceNotFound", result.Error!.Code);
    }

    [Fact]
    public async Task CreateItem_NegativeQuantity_FailsInvalidStock()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");

        var handler = new CreateItemHandler(_db_context, _current_user, _clock);
        var command = new CreateItemCommand(category_id, "Arroz", string.Empty, UnitOfMeasure.Unit, 0, space_id, -1);

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.InvalidStock", result.Error!.Code);
    }

    // --- CU-21: UpdateItem ---

    [Fact]
    public async Task UpdateItem_ValidData_Success()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5);

        var handler = new UpdateItemHandler(_db_context, _clock);
        var command = new UpdateItemCommand(
            item_id,
            "Arroz Integral",
            "Bolsa 1kg integral",
            UnitOfMeasure.Kilogram,
            3,
            "779999",
            "Marca Y",
            ExpiryAlertDaysOverride: 30,
            PurchasePrice: 1500,
            PurchaseDate: new DateOnly(2026, 10, 1),
            WarrantyUntil: new DateOnly(2027, 10, 1),
            SerialNumber: "SN123",
            Tags: ["integral", "premium"],
            Notes: "Notas del artículo",
            ExtraData: new Dictionary<string, string> { ["origin"] = "local" });

        var result = await handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        var item = await _db_context.Items.FindAsync(item_id);
        Assert.NotNull(item);
        Assert.Equal("Arroz Integral", item.Name);
        Assert.Equal("Bolsa 1kg integral", item.Description);
        Assert.Equal(UnitOfMeasure.Kilogram, item.Unit);
        Assert.Equal(3, item.MinimumStock);
        Assert.Equal("779999", item.Barcode);
        Assert.Equal("Marca Y", item.Brand);
        Assert.Equal(30, item.ExpiryAlertDaysOverride);
        Assert.Equal(1500, item.PurchasePrice);
        Assert.Equal(new DateOnly(2026, 10, 1), item.PurchaseDate);
        Assert.Equal(new DateOnly(2027, 10, 1), item.WarrantyUntil);
        Assert.Equal("SN123", item.SerialNumber);
        Assert.Equal(["integral", "premium"], item.Tags);
        Assert.Equal("Notas del artículo", item.Notes);
        Assert.Equal("local", item.ExtraData["origin"]);
    }

    [Fact]
    public async Task UpdateItem_NotFound_FailsNotFound()
    {
        var handler = new UpdateItemHandler(_db_context, _clock);
        var command = new UpdateItemCommand(Guid.NewGuid(), "Nombre", string.Empty, UnitOfMeasure.Unit, 0);

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task UpdateItem_EmptyName_FailsNameRequired()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5);

        var handler = new UpdateItemHandler(_db_context, _clock);
        var command = new UpdateItemCommand(item_id, "", string.Empty, UnitOfMeasure.Unit, 0);

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.NameRequired", result.Error!.Code);
    }

    [Fact]
    public async Task UpdateItem_StaleVersion_FailsConflict()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5);

        var handler = new UpdateItemHandler(_db_context, _clock);
        var command = new UpdateItemCommand(
            item_id,
            "Arroz Integral",
            string.Empty,
            UnitOfMeasure.Unit,
            0,
            ExpectedVersion: 99);

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Concurrency.VersionMismatch", result.Error!.Code);
        var unchanged = await _db_context.Items.FindAsync(item_id);
        Assert.NotNull(unchanged);
        Assert.Equal("Arroz", unchanged.Name);
    }

    [Fact]
    public async Task UpdateItem_MatchingVersion_ReturnsNewVersion()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5);
        var original = await _db_context.Items.FindAsync(item_id);
        var original_version = original!.Version;

        var handler = new UpdateItemHandler(_db_context, _clock);
        var result = await handler.HandleAsync(new UpdateItemCommand(
            item_id,
            "Arroz Integral",
            string.Empty,
            UnitOfMeasure.Unit,
            0,
            ExpectedVersion: original_version));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value > original_version);
    }

    // --- CU-22: DeleteItem ---

    [Fact]
    public async Task DeleteItem_NoLots_Success()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 0);

        var handler = new DeleteItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new DeleteItemCommand(item_id));

        Assert.True(result.IsSuccess);
        Assert.Null(await _db_context.Items.FirstOrDefaultAsync(i => i.Id == item_id));

        var deleted_item = await _db_context.Items.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.Id == item_id);
        Assert.NotNull(deleted_item);
        Assert.NotNull(deleted_item.DeletedAtUtc);
    }

    [Fact]
    public async Task DeleteItem_WithActiveLots_FailsHasContent()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5);

        var handler = new DeleteItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new DeleteItemCommand(item_id));

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.HasContent", result.Error!.Code);
    }

    [Fact]
    public async Task DeleteItem_WithActiveLotsAndDeleteActiveLots_DeletesLotsAndItem()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 5);

        var handler = new DeleteItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new DeleteItemCommand(item_id, DeleteActiveLots: true));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.False(await _db_context.Items.AnyAsync(i => i.Id == item_id));
        Assert.False(await _db_context.StockLots.AnyAsync(l => l.ItemId == item_id));

        var movement = await _db_context.StockMovements
            .SingleAsync(m => m.ItemId == item_id && m.Type == HomeInventory.Domain.Stock.StockMovementType.Out);
        Assert.Equal(5, movement.Quantity);
        Assert.Equal("Artículo eliminado", movement.Reason);
    }

    [Fact]
    public async Task DeleteItem_NotFound_FailsNotFound()
    {
        var handler = new DeleteItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(new DeleteItemCommand(Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task DeleteItem_StaleVersion_FailsConflict()
    {
        var space_id = await CreateSpace(SpaceType.Home, "Casa");
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Arroz", space_id, 0);

        var handler = new DeleteItemHandler(_db_context, _current_user, _clock);
        var result = await handler.HandleAsync(
            new DeleteItemCommand(item_id, ExpectedVersion: 99));

        Assert.False(result.IsSuccess);
        Assert.Equal("Concurrency.VersionMismatch", result.Error!.Code);
        Assert.NotNull(await _db_context.Items.FirstOrDefaultAsync(i => i.Id == item_id));
    }

    // --- CU-23: GetItemDetail ---

    [Fact]
    public async Task GetItemDetail_ValidItem_ReturnsDetailWithLots()
    {
        var home_id = await CreateSpace(SpaceType.Home, "Casa");
        var room_id = await CreateSpace(SpaceType.Room, "Cocina", home_id);
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Café", room_id, 3, new DateOnly(2027, 1, 1));

        var handler = new GetItemDetailHandler(_db_context);
        var result = await handler.HandleAsync(new GetItemDetailQuery(item_id));

        Assert.True(result.IsSuccess);
        var detail = result.Value!;
        Assert.Equal("Café", detail.Item.Name);
        Assert.Equal("Comida", detail.Item.CategoryName);
        Assert.Single(detail.StockLots);
        Assert.Equal(room_id, detail.StockLots[0].SpaceId);
        Assert.Equal("Cocina", detail.StockLots[0].SpaceName);
        Assert.Equal(3, detail.StockLots[0].Quantity);
        Assert.Equal(new DateOnly(2027, 1, 1), detail.StockLots[0].ExpiryDate);
    }

    [Fact]
    public async Task GetItemDetail_NotFound_FailsNotFound()
    {
        var handler = new GetItemDetailHandler(_db_context);
        var result = await handler.HandleAsync(new GetItemDetailQuery(Guid.NewGuid()));

        Assert.False(result.IsSuccess);
        Assert.Equal("Item.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task GetItemDetail_WithPrimaryAttachment_ReturnsItsId()
    {
        var home_id = await CreateSpace(SpaceType.Home, "Casa");
        var room_id = await CreateSpace(SpaceType.Room, "Cocina", home_id);
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Café", room_id, 3);
        await CreateAttachment(item_id, is_primary: false, file_name: "primera.jpg");
        var primary_id = await CreateAttachment(item_id, is_primary: true, file_name: "principal.jpg");

        var handler = new GetItemDetailHandler(_db_context);
        var result = await handler.HandleAsync(new GetItemDetailQuery(item_id));

        Assert.True(result.IsSuccess);
        Assert.Equal(primary_id, result.Value!.PrimaryAttachmentId);
    }

    [Fact]
    public async Task GetItemDetail_WithoutPrimaryAttachment_ReturnsTheOnlyPhoto()
    {
        var home_id = await CreateSpace(SpaceType.Home, "Casa");
        var room_id = await CreateSpace(SpaceType.Room, "Cocina", home_id);
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Café", room_id, 3);
        var attachment_id = await CreateAttachment(item_id, is_primary: false);

        var handler = new GetItemDetailHandler(_db_context);
        var result = await handler.HandleAsync(new GetItemDetailQuery(item_id));

        Assert.True(result.IsSuccess);
        Assert.Equal(attachment_id, result.Value!.PrimaryAttachmentId);
    }

    [Fact]
    public async Task GetItemDetail_WithoutAttachments_HasNoPhoto()
    {
        var home_id = await CreateSpace(SpaceType.Home, "Casa");
        var room_id = await CreateSpace(SpaceType.Room, "Cocina", home_id);
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Café", room_id, 3);

        var handler = new GetItemDetailHandler(_db_context);
        var result = await handler.HandleAsync(new GetItemDetailQuery(item_id));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value!.PrimaryAttachmentId);
    }

    [Fact]
    public async Task GetItemDetail_IgnoresAttachmentsOfOtherItems()
    {
        var home_id = await CreateSpace(SpaceType.Home, "Casa");
        var room_id = await CreateSpace(SpaceType.Room, "Cocina", home_id);
        var category_id = await CreateCategory("Comida");
        var item_id = await CreateItem(category_id, "Café", room_id, 3);
        var other_item_id = await CreateItem(category_id, "Té", room_id, 2);
        await CreateAttachment(other_item_id, is_primary: true);

        var handler = new GetItemDetailHandler(_db_context);
        var result = await handler.HandleAsync(new GetItemDetailQuery(item_id));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value!.PrimaryAttachmentId);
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

    private async Task<Guid> CreateAttachment(Guid item_id, bool is_primary, string file_name = "foto.jpg")
    {
        var attachment = Attachment.Create(
            _household_id,
            AttachmentOwnerType.Item,
            item_id,
            $"photos/{file_name}",
            $"photos/thumb-{file_name}",
            "image/jpeg",
            128,
            is_primary);
        await _db_context.Attachments.AddAsync(attachment);
        await _db_context.SaveChangesAsync();
        return attachment.Id;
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
