using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class AppDbContextTests
{
    static AppDbContextTests()
    {
        SQLitePCL.Batteries_V2.Init();
    }

    [Fact]
    public void Query_UsesHouseholdFilter()
    {
        using var connection = CreateConnection();
        var first_household_id = Guid.NewGuid();
        var second_household_id = Guid.NewGuid();
        using var first_context = CreateContext(connection, first_household_id);
        first_context.Database.EnsureCreated();
        first_context.Categories.Add(CreateCategory(first_household_id, "Comida"));
        first_context.SaveChanges();

        using var second_context = CreateContext(connection, second_household_id);

        Assert.Empty(second_context.Categories.ToList());
    }

    [Fact]
    public void Save_RejectsStaleVersion()
    {
        using var connection = CreateConnection();
        var household_id = Guid.NewGuid();
        using var first_context = CreateContext(connection, household_id);
        first_context.Database.EnsureCreated();
        var space = Space.Create(household_id, SpaceType.Home, "Casa", null, null).Value!;
        first_context.Spaces.Add(space);
        first_context.SaveChanges();

        using var second_context = CreateContext(connection, household_id);
        var first_copy = first_context.Spaces.Single();
        var second_copy = second_context.Spaces.Single();
        var dimensions = Dimensions.Create(100, 100, 100).Value!;
        first_copy.UpdateLayout(new Position3D(1, 0, 0), dimensions, 0, "#111111", DateTimeOffset.UtcNow);
        second_copy.UpdateLayout(new Position3D(2, 0, 0), dimensions, 0, "#222222", DateTimeOffset.UtcNow);
        first_context.SaveChanges();

        Assert.Throws<DbUpdateConcurrencyException>(() => second_context.SaveChanges());
    }

    [Fact]
    public void Query_ExcludesLogicallyDeletedEntities()
    {
        using var connection = CreateConnection();
        var household_id = Guid.NewGuid();
        using var context = CreateContext(connection, household_id);
        context.Database.EnsureCreated();
        var space = Space.Create(household_id, SpaceType.Home, "Casa", null, null).Value!;
        context.Spaces.Add(space);
        context.SaveChanges();

        space.Delete(DateTimeOffset.UtcNow);
        context.SaveChanges();

        Assert.Empty(context.Spaces.ToList());
        Assert.Single(context.Spaces.IgnoreQueryFilters().ToList());
    }

    [Fact]
    public async Task Seed_AddsSystemCategoriesIdempotently()
    {
        using var connection = CreateConnection();
        var household_id = Guid.NewGuid();
        using var context = CreateContext(connection, household_id);
        context.Database.EnsureCreated();
        var seeder = new SystemCategorySeeder();

        await seeder.SeedAsync(context, CancellationToken.None);
        await seeder.SeedAsync(context, CancellationToken.None);

        Assert.Equal(7, context.Categories.Count());
        Assert.Equal(10, context.CategoryFields.Count());
    }

    private static Category CreateCategory(Guid household_id, string name) =>
        Category.Create(household_id, name, "box", "#44AA66", true, 14).Value!;

    private static SqliteConnection CreateConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return connection;
    }

    private static AppDbContext CreateContext(SqliteConnection connection, Guid household_id)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        return new AppDbContext(options, household_id);
    }
}
