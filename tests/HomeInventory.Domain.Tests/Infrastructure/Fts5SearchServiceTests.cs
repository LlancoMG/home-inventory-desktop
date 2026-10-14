using HomeInventory.Domain.Items;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class Fts5SearchServiceTests
{
    static Fts5SearchServiceTests()
    {
        SQLitePCL.Batteries_V2.Init();
    }

    [Fact]
    public async Task SearchAsync_FindsIndexedItemWithoutDiacritics()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var household_id = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var context = new AppDbContext(options, household_id);
        await context.Database.EnsureCreatedAsync();
        var creation = Item.Create(household_id, Guid.NewGuid(), "Leche entera", "Láctea", UnitOfMeasure.Liter, 1, Guid.NewGuid(), 2, null, null, "Marca", null).Value!;
        context.Items.Add(creation.Item);
        await context.SaveChangesAsync();

        var service = new Fts5SearchService();
        await service.IndexItemAsync(context, creation.Item, "Comida", "Casa / Cocina", CancellationToken.None);

        var results = await service.SearchAsync(context, "lactea", 10, CancellationToken.None);

        var result = Assert.Single(results);
        Assert.Equal(creation.Item.Id, result.ItemId);
        Assert.Equal("Leche entera", result.Name);
    }
}
