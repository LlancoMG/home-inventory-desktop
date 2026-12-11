using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Items;

public sealed class ListItemsTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly AppDbContext _db_context;
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

    public ListItemsTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task ListItems_ReturnsEveryItemSortedByName_WithStatusAndPath()
    {
        var casa = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        var cocina = Space.Create(_household_id, SpaceType.Room, "Cocina", SpaceType.Home, casa.Id).Value!;
        _db_context.Spaces.AddRange(casa, cocina);
        var comida = Category.Create(_household_id, "Comida", "food", "#FFFFFF", false, 7).Value!;
        var herramientas = Category.Create(_household_id, "Herramientas", "tool", "#FFFFFF", false, null).Value!;
        _db_context.Categories.AddRange(comida, herramientas);

        AddItem(comida.Id, cocina.Id, "Yogur", quantity: 2, expiry: new DateOnly(2026, 12, 14));
        AddItem(comida.Id, cocina.Id, "Arroz", quantity: 1, minimum: 3);
        AddItem(herramientas.Id, casa.Id, "Martillo", quantity: 1);
        AddItem(comida.Id, cocina.Id, "Leche vencida", quantity: 1, expiry: new DateOnly(2026, 12, 1));
        AddItem(comida.Id, cocina.Id, "Fideos lejanos", quantity: 4, expiry: new DateOnly(2027, 3, 1));
        await _db_context.SaveChangesAsync();

        var result = await new ListItemsHandler(_db_context, _clock).HandleAsync(new ListItemsQuery());

        Assert.True(result.IsSuccess);
        var rows = result.Value!;
        Assert.Equal(["Arroz", "Fideos lejanos", "Leche vencida", "Martillo", "Yogur"], rows.Select(row => row.Name));

        var arroz = rows.Single(row => row.Name == "Arroz");
        Assert.True(arroz.IsLowStock);
        Assert.False(arroz.IsOutOfStock);
        Assert.Equal("Casa › Cocina", arroz.LocationPath);
        Assert.Equal("Comida", arroz.CategoryName);

        var yogur = rows.Single(row => row.Name == "Yogur");
        Assert.True(yogur.IsExpiringSoon);
        Assert.Equal(new DateOnly(2026, 12, 14), yogur.NearestExpiry);

        Assert.True(rows.Single(row => row.Name == "Leche vencida").IsExpiringSoon);
        Assert.False(rows.Single(row => row.Name == "Fideos lejanos").IsExpiringSoon);

        var martillo = rows.Single(row => row.Name == "Martillo");
        Assert.False(martillo.IsLowStock);
        Assert.False(martillo.IsExpiringSoon);
        Assert.Equal("Casa", martillo.LocationPath);
        Assert.Equal(herramientas.Id, martillo.CategoryId);
    }

    [Fact]
    public async Task ListItems_ItemWithoutUnits_IsOutOfStockButNotLowStock()
    {
        var casa = Space.Create(_household_id, SpaceType.Home, "Casa", null, null).Value!;
        _db_context.Spaces.Add(casa);
        var comida = Category.Create(_household_id, "Comida", "food", "#FFFFFF", false, null).Value!;
        _db_context.Categories.Add(comida);
        AddItem(comida.Id, casa.Id, "Azúcar", quantity: 0, minimum: 2, expiry: new DateOnly(2026, 12, 11));
        await _db_context.SaveChangesAsync();

        var result = await new ListItemsHandler(_db_context, _clock).HandleAsync(new ListItemsQuery());

        var row = Assert.Single(result.Value!);
        Assert.True(row.IsOutOfStock);
        Assert.False(row.IsLowStock);
        Assert.Equal(0, row.TotalQuantity);
        // Un lote agotado ya no cuenta para el vencimiento.
        Assert.False(row.IsExpiringSoon);
        Assert.Null(row.NearestExpiry);
        Assert.Equal(string.Empty, row.LocationPath);
    }

    [Fact]
    public async Task ListItems_EmptyHousehold_ReturnsEmptyList()
    {
        var result = await new ListItemsHandler(_db_context, _clock).HandleAsync(new ListItemsQuery());

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    private void AddItem(
        Guid category_id,
        Guid space_id,
        string name,
        decimal quantity,
        decimal minimum = 0,
        DateOnly? expiry = null)
    {
        var creation = Item.Create(
            _household_id,
            category_id,
            name,
            string.Empty,
            UnitOfMeasure.Unit,
            minimum,
            space_id,
            quantity,
            expiry,
            null,
            null,
            null).Value!;
        _db_context.Items.Add(creation.Item);
        _db_context.StockLots.Add(creation.FirstLot);
    }

    private sealed class FixedClock(DateTimeOffset utc_now) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utc_now;
    }
}
