using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Users;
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
    public void Households_QueryUsesCurrentHousehold()
    {
        using var connection = CreateConnection();
        var first_household_id = Guid.NewGuid();
        var second_household_id = Guid.NewGuid();
        using var first_context = CreateContext(connection, first_household_id);
        first_context.Database.EnsureCreated();
        first_context.Households.Add(Household.Create(first_household_id, "Mi hogar").Value!);
        first_context.SaveChanges();

        using var second_context = CreateContext(connection, second_household_id);

        Assert.Empty(second_context.Households.ToList());
        Assert.Single(first_context.Households.ToList());
    }

    [Fact]
    public void UserAccounts_QueryUsesHouseholdFilter()
    {
        using var connection = CreateConnection();
        var first_household_id = Guid.NewGuid();
        var second_household_id = Guid.NewGuid();
        using var first_context = CreateContext(connection, first_household_id);
        first_context.Database.EnsureCreated();
        var user = UserAccount.Create(
            first_household_id,
            "ana",
            "Ana",
            "hash",
            DateTimeOffset.UtcNow).Value!;
        first_context.UserAccounts.Add(user);
        first_context.SaveChanges();

        using var second_context = CreateContext(connection, second_household_id);

        Assert.Empty(second_context.UserAccounts.ToList());
        Assert.Single(first_context.UserAccounts.ToList());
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
    public void SaveChanges_StampsAuthorship()
    {
        using var connection = CreateConnection();
        var household_id = Guid.NewGuid();
        var user_id = Guid.NewGuid();
        using var context = CreateContext(connection, household_id, user_id);
        context.Database.EnsureCreated();
        var category = CreateCategory(household_id, "Comida");
        context.Categories.Add(category);
        context.SaveChanges();

        Assert.Equal(user_id, category.CreatedByUserId);
        Assert.Equal(user_id, category.UpdatedByUserId);

        Assert.True(category.Update("Alimentos", "box", "#44AA66", 14, DateTimeOffset.UtcNow).IsSuccess);
        context.SaveChanges();

        Assert.Equal(user_id, category.CreatedByUserId);
        Assert.Equal(user_id, category.UpdatedByUserId);
    }

    [Fact]
    public async Task SaveChanges_KeepsCreatedAuthorAndUpdatesModifiedAuthor()
    {
        using var connection = CreateConnection();
        var household_id = Guid.NewGuid();
        var first_user_id = Guid.NewGuid();
        var second_user_id = Guid.NewGuid();
        Guid category_id;

        using (var first_context = CreateContext(connection, household_id, first_user_id))
        {
            await first_context.Database.EnsureCreatedAsync();
            var category = CreateCategory(household_id, "Comida");
            first_context.Categories.Add(category);
            await first_context.SaveChangesAsync();
            category_id = category.Id;
        }

        using (var second_context = CreateContext(connection, household_id, second_user_id))
        {
            var category = await second_context.Categories.SingleAsync(item => item.Id == category_id);
            Assert.True(category.Update("Alimentos", "box", "#44AA66", 14, DateTimeOffset.UtcNow).IsSuccess);
            await second_context.SaveChangesAsync();
        }

        using var verification_context = CreateContext(connection, household_id);
        var stored = await verification_context.Categories.SingleAsync(item => item.Id == category_id);
        Assert.Equal(first_user_id, stored.CreatedByUserId);
        Assert.Equal(second_user_id, stored.UpdatedByUserId);
    }

    [Fact]
    public async Task SaveChangesAsync_StampsAuthorship()
    {
        using var connection = CreateConnection();
        var household_id = Guid.NewGuid();
        var user_id = Guid.NewGuid();
        using var context = CreateContext(connection, household_id, user_id);
        await context.Database.EnsureCreatedAsync();
        var category = CreateCategory(household_id, "Comida");
        context.Categories.Add(category);

        await context.SaveChangesAsync();

        Assert.Equal(user_id, category.CreatedByUserId);
        Assert.Equal(user_id, category.UpdatedByUserId);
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

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Hexágono")]
    public void Query_ReadsUnknownStoredShapeAsRectangle(string stored_shape)
    {
        using var connection = CreateConnection();
        var household_id = Guid.NewGuid();
        using var context = CreateContext(connection, household_id);
        context.Database.EnsureCreated();
        var space = Space.Create(household_id, SpaceType.Home, "Casa", null, null).Value!;
        context.Spaces.Add(space);
        context.SaveChanges();

        // Bases creadas antes de existir las figuras guardaron el texto vacío.
        context.Database.ExecuteSqlRaw(
            "UPDATE spaces SET ShapeKind = {0} WHERE Id = {1}",
            stored_shape,
            space.Id);
        context.ChangeTracker.Clear();

        var stored = context.Spaces.Single();

        Assert.Equal(SpaceShapeKind.Rectangle, stored.ShapeKind);
    }

    [Fact]
    public void Save_PersistsTheShapeName()
    {
        using var connection = CreateConnection();
        var household_id = Guid.NewGuid();
        using var context = CreateContext(connection, household_id);
        context.Database.EnsureCreated();
        var space = Space.Create(household_id, SpaceType.Home, "Casa", null, null).Value!;
        context.Spaces.Add(space);
        context.SaveChanges();
        Assert.True(space.UpdateShape(SpaceShapeKind.Ellipse, null, DateTimeOffset.UtcNow).IsSuccess);
        context.SaveChanges();
        context.ChangeTracker.Clear();

        var stored_shape = context.Database
            .SqlQueryRaw<string>("SELECT ShapeKind AS Value FROM spaces")
            .Single();

        Assert.Equal("Ellipse", stored_shape);
        Assert.Equal(SpaceShapeKind.Ellipse, context.Spaces.Single().ShapeKind);
    }

    private static Category CreateCategory(Guid household_id, string name) =>
        Category.Create(household_id, name, "box", "#44AA66", true, 14).Value!;

    private static SqliteConnection CreateConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return connection;
    }

    private static AppDbContext CreateContext(
        SqliteConnection connection,
        Guid household_id,
        Guid? current_user_id = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        return new AppDbContext(options, household_id, current_user_id);
    }
}
