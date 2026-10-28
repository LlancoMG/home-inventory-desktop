using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class TestDataGeneratorTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _householdId = Guid.NewGuid();
    private readonly AppDbContext _dbContext;

    public TestDataGeneratorTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new AppDbContext(options, _householdId);
        _dbContext.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task GenerateAsync_SmallDataset_CreatesCoherentHierarchyAndFtsIndex()
    {
        var generator = new TestDataGenerator();
        var options = new TestDataOptions(ItemCount: 150, Seed: 1234, IndexInFts: true);

        var result = await generator.GenerateAsync(_dbContext, options);

        Assert.Equal(150, result.ItemsCount);
        Assert.Equal(150, result.StockLotsCount);
        Assert.True(result.SpacesCount >= 10);

        // Validar conteos en la BD
        var dbItemsCount = await _dbContext.Items.CountAsync();
        var dbLotsCount = await _dbContext.StockLots.CountAsync();
        var dbSpacesCount = await _dbContext.Spaces.CountAsync();
        var dbCategoriesCount = await _dbContext.Categories.CountAsync();

        Assert.Equal(150, dbItemsCount);
        Assert.Equal(150, dbLotsCount);
        Assert.True(dbSpacesCount >= 20);
        Assert.True(dbCategoriesCount >= 7);

        // Validar jerarquía de espacios (Home es raíz, Rooms hijos de Home, Furniture hijos de Room, etc.)
        var home = await _dbContext.Spaces.FirstOrDefaultAsync(s => s.Type == SpaceType.Home);
        Assert.NotNull(home);
        Assert.Null(home!.ParentId);

        var rooms = await _dbContext.Spaces.Where(s => s.Type == SpaceType.Room).ToListAsync();
        Assert.NotEmpty(rooms);
        Assert.All(rooms, r => Assert.Equal(home.Id, r.ParentId));

        var furnitures = await _dbContext.Spaces.Where(s => s.Type == SpaceType.Furniture).ToListAsync();
        Assert.NotEmpty(furnitures);
        Assert.All(furnitures, f => Assert.Contains(f.ParentId, rooms.Select(r => (Guid?)r.Id)));

        // Validar que los lotes tengan cantidades válidas
        var lots = await _dbContext.StockLots.ToListAsync();
        Assert.All(lots, l => Assert.True(l.Quantity > 0));

        // Validar búsqueda en FTS5
        var searchService = new Fts5SearchService(_dbContext);
        var searchResults = await searchService.SearchAsync(_dbContext, "Arroz", 10, CancellationToken.None);
        Assert.NotEmpty(searchResults);
        Assert.All(searchResults, r => Assert.Contains("Arroz", r.Name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GenerateAsync_OneThousandItems_CompletesQuicklyWithinBudgets()
    {
        var generator = new TestDataGenerator();
        var options = new TestDataOptions(ItemCount: 1000, Seed: 42, IndexInFts: true);

        var result = await generator.GenerateAsync(_dbContext, options);

        Assert.Equal(1000, result.ItemsCount);
        Assert.Equal(1000, result.StockLotsCount);
        Assert.True(result.Elapsed.TotalSeconds < 30, $"La generación de 1.000 artículos tardó {result.Elapsed.TotalSeconds} s, superando el presupuesto.");

        // Búsqueda en 1.000 artículos debe tardar menos de 200 ms
        var searchService = new Fts5SearchService(_dbContext);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var results = await searchService.SearchAsync(_dbContext, "Destornillador", 20, CancellationToken.None);
        sw.Stop();

        Assert.NotEmpty(results);
        Assert.True(sw.ElapsedMilliseconds < 200, $"La búsqueda tardó {sw.ElapsedMilliseconds} ms, superando la meta de 200 ms.");
    }

    [Fact]
    public async Task GenerateAsync_NullArguments_ThrowsException()
    {
        var generator = new TestDataGenerator();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            generator.GenerateAsync(null!, new TestDataOptions(10)));

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            generator.GenerateAsync(_dbContext, null!));
    }
}
