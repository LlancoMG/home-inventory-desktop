using HomeInventory.Application.Common;
using HomeInventory.Application.Search;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Search;

public sealed class SearchItemsTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;

    public SearchItemsTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();

        _clock = new TestClock(new DateTimeOffset(2026, 10, 19, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SearchItems_EmptySearchText_ReturnsValidationError(string search_text)
    {
        var search_service = new StubSearchService([]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery(search_text));

        Assert.True(result.IsFailure);
        Assert.NotNull(result.Error);
        Assert.Equal(SearchErrors.EmptySearchText.Code, result.Error.Code);
    }

    [Fact]
    public async Task SearchItems_NoMatchesFromSearchService_ReturnsEmptyResults()
    {
        var search_service = new StubSearchService([]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("no_existe"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Empty(result.Value.Results);
        Assert.Equal(0, result.Value.TotalCount);
    }

    [Fact]
    public async Task SearchItems_MatchingItems_ReturnsResultsWithHierarchicalLocationPath()
    {
        var casa = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cocina = Space.Create(_household_id, SpaceType.Room, "Cocina", SpaceType.Home, casa.Id).Value!;
        var alacena = Space.Create(_household_id, SpaceType.Furniture, "Alacena", SpaceType.Room, cocina.Id).Value!;
        _db_context.Spaces.AddRange(casa, cocina, alacena);

        var category = Category.Create(_household_id, "Alimentos", "food", "#FFFFFF", false, 14).Value!;
        _db_context.Categories.Add(category);

        var item = CreateTestItem(
            category.Id,
            alacena.Id,
            "Arroz Integral",
            "1kg",
            UnitOfMeasure.Kilogram,
            minimum_stock: 2,
            first_quantity: 5);
        await _db_context.SaveChangesAsync();

        var search_service = new StubSearchService([new SearchResultItem(item.Id, item.Name, 1.0)]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("arroz"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var search_result = Assert.Single(result.Value.Results);
        Assert.Equal(item.Id, search_result.ItemId);
        Assert.Equal("Arroz Integral", search_result.Name);
        Assert.Equal("Alimentos", search_result.CategoryName);
        Assert.Equal("Casa › Cocina › Alacena", search_result.LocationPath);
        Assert.Equal(5, search_result.TotalQuantity);
        Assert.Equal(UnitOfMeasure.Kilogram, search_result.Unit);
    }

    [Fact]
    public async Task SearchItems_PreservesRankOrder()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var category = Category.Create(_household_id, "General", "tag", "#FFF", false, null).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.Add(category);

        var item1 = CreateTestItem(category.Id, space.Id, "Item Uno");
        var item2 = CreateTestItem(category.Id, space.Id, "Item Dos");
        await _db_context.SaveChangesAsync();

        // Stub returns item2 first, then item1
        var search_service = new StubSearchService([
            new SearchResultItem(item2.Id, item2.Name, 0.9),
            new SearchResultItem(item1.Id, item1.Name, 0.4)
        ]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("item"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(2, result.Value.Results.Count);
        Assert.Equal(item2.Id, result.Value.Results[0].ItemId);
        Assert.Equal(item1.Id, result.Value.Results[1].ItemId);
    }

    [Fact]
    public async Task SearchItems_FilterByCategory_ExcludesOtherCategories()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cat1 = Category.Create(_household_id, "Comida", "food", "#FFF", false, null).Value!;
        var cat2 = Category.Create(_household_id, "Herramientas", "tool", "#FFF", false, null).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.AddRange(cat1, cat2);

        var item1 = CreateTestItem(cat1.Id, space.Id, "Manzana", first_quantity: 3);
        var item2 = CreateTestItem(cat2.Id, space.Id, "Martillo", first_quantity: 1);
        await _db_context.SaveChangesAsync();

        var search_service = new StubSearchService([
            new SearchResultItem(item1.Id, item1.Name, 1.0),
            new SearchResultItem(item2.Id, item2.Name, 1.0)
        ]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("m", CategoryId: cat1.Id));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Equal(item1.Id, match.ItemId);
    }

    [Fact]
    public async Task SearchItems_FilterBySpace_ExcludesItemsInOtherSpaces()
    {
        var casa = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var room1 = Space.Create(_household_id, SpaceType.Room, "Cocina", SpaceType.Home, casa.Id).Value!;
        var room2 = Space.Create(_household_id, SpaceType.Room, "Garaje", SpaceType.Home, casa.Id).Value!;
        var cat = Category.Create(_household_id, "General", "tag", "#FFF", false, null).Value!;
        _db_context.Spaces.AddRange(casa, room1, room2);
        _db_context.Categories.Add(cat);

        var item1 = CreateTestItem(cat.Id, room1.Id, "Aceite Cocina", first_quantity: 2);
        var item2 = CreateTestItem(cat.Id, room2.Id, "Aceite Motor", first_quantity: 1);
        await _db_context.SaveChangesAsync();

        var search_service = new StubSearchService([
            new SearchResultItem(item1.Id, item1.Name, 1.0),
            new SearchResultItem(item2.Id, item2.Name, 1.0)
        ]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("aceite", SpaceId: room1.Id));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Equal(item1.Id, match.ItemId);
    }

    [Fact]
    public async Task SearchItems_FilterByStatus_LowStock_ReturnsOnlyLowStockItems()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cat = Category.Create(_household_id, "General", "tag", "#FFF", false, null).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.Add(cat);

        // item1: min stock 5, quantity 2 => low stock
        var item1 = CreateTestItem(cat.Id, space.Id, "Item Poco Stock", minimum_stock: 5, first_quantity: 2);
        // item2: min stock 2, quantity 10 => normal stock
        var item2 = CreateTestItem(cat.Id, space.Id, "Item Stock Normal", minimum_stock: 2, first_quantity: 10);
        await _db_context.SaveChangesAsync();

        var search_service = new StubSearchService([
            new SearchResultItem(item1.Id, item1.Name, 1.0),
            new SearchResultItem(item2.Id, item2.Name, 1.0)
        ]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("item", StatusFilter: ItemStatusFilter.LowStock));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Equal(item1.Id, match.ItemId);
    }

    [Fact]
    public async Task SearchItems_FilterByStatus_OutOfStock_ReturnsOnlyItemsWithZeroStock()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cat = Category.Create(_household_id, "General", "tag", "#FFF", false, null).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.Add(cat);

        var item1 = CreateTestItem(cat.Id, space.Id, "Item Agotado", minimum_stock: 1, first_quantity: 0);
        var item2 = CreateTestItem(cat.Id, space.Id, "Item Con Stock", minimum_stock: 1, first_quantity: 5);
        await _db_context.SaveChangesAsync();

        var search_service = new StubSearchService([
            new SearchResultItem(item1.Id, item1.Name, 1.0),
            new SearchResultItem(item2.Id, item2.Name, 1.0)
        ]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("item", StatusFilter: ItemStatusFilter.OutOfStock));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Equal(item1.Id, match.ItemId);
    }

    [Fact]
    public async Task SearchItems_FilterByStatus_ExpiringSoon_ReturnsOnlyExpiringItems()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cat = Category.Create(_household_id, "Lácteos", "milk", "#FFF", false, 7).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.Add(cat);

        // clock is 2026-10-19. alert days is 7.
        // item1: expires 2026-10-23 (in 4 days) => expiring soon!
        var item1 = CreateTestItem(
            cat.Id,
            space.Id,
            "Leche Fresca",
            first_quantity: 1,
            expiry_date: new DateOnly(2026, 10, 23));

        // item2: expires 2026-12-01 (in > 1 month) => not expiring soon
        var item2 = CreateTestItem(
            cat.Id,
            space.Id,
            "Leche Larga Vida",
            first_quantity: 1,
            expiry_date: new DateOnly(2026, 12, 1));

        await _db_context.SaveChangesAsync();

        var search_service = new StubSearchService([
            new SearchResultItem(item1.Id, item1.Name, 1.0),
            new SearchResultItem(item2.Id, item2.Name, 1.0)
        ]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("leche", StatusFilter: ItemStatusFilter.ExpiringSoon));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Equal(item1.Id, match.ItemId);
    }

    [Fact]
    public async Task SearchItems_FilterByStatus_ExpiringSoon_UsesTheHouseholdThreshold()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cat = Category.Create(_household_id, "Lácteos", "milk", "#FFF", false, null).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.Add(cat);
        _db_context.AlertSettings.Add(
            AlertSettings.Create(_household_id, expiry_alert_days: 5).Value!);

        // clock is 2026-10-19 and the household threshold is 5 days.
        var near = CreateTestItem(
            cat.Id,
            space.Id,
            "Leche Corta",
            first_quantity: 1,
            expiry_date: new DateOnly(2026, 10, 22));
        var far = CreateTestItem(
            cat.Id,
            space.Id,
            "Leche Larga",
            first_quantity: 1,
            expiry_date: new DateOnly(2026, 10, 29));
        await _db_context.SaveChangesAsync();

        var search_service = new StubSearchService([
            new SearchResultItem(near.Id, near.Name, 1.0),
            new SearchResultItem(far.Id, far.Name, 1.0)
        ]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(
            new SearchItemsQuery("leche", StatusFilter: ItemStatusFilter.ExpiringSoon));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Equal(near.Id, match.ItemId);
    }

    [Fact]
    public async Task SearchItems_MultipleLotsInDifferentSpaces_BuildsJoinedLocations()
    {
        var casa = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var room1 = Space.Create(_household_id, SpaceType.Room, "Cocina", SpaceType.Home, casa.Id).Value!;
        var room2 = Space.Create(_household_id, SpaceType.Room, "Despensa", SpaceType.Home, casa.Id).Value!;
        var cat = Category.Create(_household_id, "Comida", "food", "#FFF", false, null).Value!;
        _db_context.Spaces.AddRange(casa, room1, room2);
        _db_context.Categories.Add(cat);

        var item = CreateTestItem(cat.Id, room1.Id, "Café en grano", first_quantity: 2);
        // Add another lot in room2
        var second_lot = StockLot.Create(_household_id, item.Id, room2.Id, 3, null).Value!;
        _db_context.StockLots.Add(second_lot);
        await _db_context.SaveChangesAsync();

        var search_service = new StubSearchService([new SearchResultItem(item.Id, item.Name, 1.0)]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("café"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Contains("Cocina", match.LocationPath);
        Assert.Contains("Despensa", match.LocationPath);
        Assert.Equal(5, match.TotalQuantity);
    }

    [Fact]
    public async Task SearchItems_ByExactBarcode_FindsTheItemEvenWithoutFtsMatches()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cat = Category.Create(_household_id, "Comida", "food", "#FFF", false, null).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.Add(cat);

        var item = CreateTestItem(
            cat.Id,
            space.Id,
            "Arroz integral",
            first_quantity: 1,
            barcode: "8412345678905");
        await _db_context.SaveChangesAsync();

        var handler = new SearchItemsHandler(_db_context, new StubSearchService([]), _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("8412345678905"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Equal(item.Id, match.ItemId);
    }

    [Fact]
    public async Task SearchItems_ByBarcode_TrimsTheScannedCode()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cat = Category.Create(_household_id, "Comida", "food", "#FFF", false, null).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.Add(cat);

        var item = CreateTestItem(
            cat.Id,
            space.Id,
            "Arroz integral",
            first_quantity: 1,
            barcode: "8412345678905");
        await _db_context.SaveChangesAsync();

        var handler = new SearchItemsHandler(_db_context, new StubSearchService([]), _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("  8412345678905  "));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Equal(item.Id, match.ItemId);
    }

    [Fact]
    public async Task SearchItems_ByBarcode_DeduplicatesTheFtsMatchAndPlacesItFirst()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cat = Category.Create(_household_id, "Comida", "food", "#FFF", false, null).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.Add(cat);

        var barcode_item = CreateTestItem(
            cat.Id,
            space.Id,
            "Arroz integral",
            first_quantity: 1,
            barcode: "8412345678905");
        var other_item = CreateTestItem(cat.Id, space.Id, "Arroz blanco", first_quantity: 1);
        await _db_context.SaveChangesAsync();

        var search_service = new StubSearchService([
            new SearchResultItem(other_item.Id, other_item.Name, 0.9),
            new SearchResultItem(barcode_item.Id, barcode_item.Name, 0.5)
        ]);
        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("8412345678905"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(2, result.Value.Results.Count);
        Assert.Equal(barcode_item.Id, result.Value.Results[0].ItemId);
        Assert.Equal(other_item.Id, result.Value.Results[1].ItemId);
    }

    [Fact]
    public async Task SearchItems_WithDifferentBarcode_DoesNotMatch()
    {
        var space = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cat = Category.Create(_household_id, "Comida", "food", "#FFF", false, null).Value!;
        _db_context.Spaces.Add(space);
        _db_context.Categories.Add(cat);

        CreateTestItem(
            cat.Id,
            space.Id,
            "Arroz integral",
            first_quantity: 1,
            barcode: "8412345678905");
        await _db_context.SaveChangesAsync();

        var handler = new SearchItemsHandler(_db_context, new StubSearchService([]), _clock);

        var result = await handler.HandleAsync(new SearchItemsQuery("8412345678906"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Empty(result.Value.Results);
    }

    [Fact]
    public async Task SearchItems_WithRealFts5SearchService_EndToEndSuccess()
    {
        var casa = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cocina = Space.Create(_household_id, SpaceType.Room, "Cocina", SpaceType.Home, casa.Id).Value!;
        _db_context.Spaces.AddRange(casa, cocina);

        var cat = Category.Create(_household_id, "Despensa", "box", "#FFF", false, null).Value!;
        _db_context.Categories.Add(cat);

        var item = CreateTestItem(cat.Id, cocina.Id, "Harina de Trigo", description: "0000 para repostería", first_quantity: 4);
        await _db_context.SaveChangesAsync();

        var search_service = new Fts5SearchService(_db_context);
        await search_service.EnsureCreatedAsync(_db_context, CancellationToken.None);
        await search_service.IndexItemAsync(_db_context, item, cat.Name, "Casa › Cocina", CancellationToken.None);

        var handler = new SearchItemsHandler(_db_context, search_service, _clock);

        // Search for a word in the description
        var result = await handler.HandleAsync(new SearchItemsQuery("reposteria"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var match = Assert.Single(result.Value.Results);
        Assert.Equal(item.Id, match.ItemId);
        Assert.Equal("Harina de Trigo", match.Name);
        Assert.Equal("Casa › Cocina", match.LocationPath);
        Assert.Equal(4, match.TotalQuantity);
    }

    private Item CreateTestItem(
        Guid category_id,
        Guid space_id,
        string name,
        string description = "",
        UnitOfMeasure unit = UnitOfMeasure.Unit,
        decimal minimum_stock = 0,
        decimal first_quantity = 1,
        DateOnly? expiry_date = null,
        string? barcode = null)
    {
        var creation = Item.Create(
            _household_id,
            category_id,
            name,
            description,
            unit,
            minimum_stock,
            space_id,
            first_quantity,
            expiry_date,
            barcode,
            null,
            null).Value!;

        _db_context.Items.Add(creation.Item);
        _db_context.StockLots.Add(creation.FirstLot);
        return creation.Item;
    }

    private sealed class StubSearchService : ISearchService
    {
        private readonly IReadOnlyList<SearchResultItem> _results;

        public StubSearchService(IReadOnlyList<SearchResultItem> results)
        {
            _results = results;
        }

        public Task<IReadOnlyList<SearchResultItem>> SearchAsync(string search_text, int limit, CancellationToken cancellation_token)
        {
            return Task.FromResult(_results);
        }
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
