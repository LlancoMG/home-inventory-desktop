using HomeInventory.Application.Categories;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Catalog;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Categories;

public sealed class CategoryUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public CategoryUseCasesTests()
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

    // --- CU-10: CreateCategory ---

    [Fact]
    public async Task CreateCategory_ValidData_Success()
    {
        var handler = new CreateCategoryHandler(_db_context, _current_user);
        var command = new CreateCategoryCommand("Herramientas", "wrench", "#FFAA00", 30);

        var result = await handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);

        var created = await _db_context.Categories.FindAsync(result.Value);
        Assert.NotNull(created);
        Assert.Equal("Herramientas", created.Name);
        Assert.Equal("wrench", created.Icon);
        Assert.Equal("#FFAA00", created.Color);
        Assert.Equal(30, created.ExpiryAlertDays);
        Assert.False(created.IsSystem);
    }

    [Fact]
    public async Task CreateCategory_EmptyName_FailsNameRequired()
    {
        var handler = new CreateCategoryHandler(_db_context, _current_user);
        var command = new CreateCategoryCommand("   ");

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.NameRequired", result.Error!.Code);
    }

    [Fact]
    public async Task CreateCategory_DuplicateNameSameHousehold_FailsNameAlreadyExists()
    {
        var handler = new CreateCategoryHandler(_db_context, _current_user);
        await handler.HandleAsync(new CreateCategoryCommand("Comida"));

        var result = await handler.HandleAsync(new CreateCategoryCommand("  comida  "));

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.NameAlreadyExists", result.Error!.Code);
    }

    [Fact]
    public async Task CreateCategory_NegativeExpiryAlertDays_FailsInvalidExpiryAlert()
    {
        var handler = new CreateCategoryHandler(_db_context, _current_user);
        var command = new CreateCategoryCommand("Electrónica", ExpiryAlertDays: -1);

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.InvalidExpiryAlert", result.Error!.Code);
    }

    // --- CU-11: UpdateCategory ---

    [Fact]
    public async Task UpdateCategory_ValidData_Success()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var category_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Comida"))).Value;

        var update_handler = new UpdateCategoryHandler(_db_context, _clock);
        var command = new UpdateCategoryCommand(category_id, "Alimentos y Bebidas", "utensils", "#33CC33", 7);

        var result = await update_handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        var updated = await _db_context.Categories.FindAsync(category_id);
        Assert.NotNull(updated);
        Assert.Equal("Alimentos y Bebidas", updated.Name);
        Assert.Equal("utensils", updated.Icon);
        Assert.Equal("#33CC33", updated.Color);
        Assert.Equal(7, updated.ExpiryAlertDays);
    }

    [Fact]
    public async Task UpdateCategory_NotFound_FailsNotFound()
    {
        var handler = new UpdateCategoryHandler(_db_context, _clock);
        var command = new UpdateCategoryCommand(Guid.NewGuid(), "Nombre");

        var result = await handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task UpdateCategory_EmptyName_FailsNameRequired()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var category_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Comida"))).Value;

        var update_handler = new UpdateCategoryHandler(_db_context, _clock);
        var command = new UpdateCategoryCommand(category_id, "");

        var result = await update_handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.NameRequired", result.Error!.Code);
    }

    [Fact]
    public async Task UpdateCategory_DuplicateNameToExistingOtherCategory_FailsNameAlreadyExists()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        await create_handler.HandleAsync(new CreateCategoryCommand("Comida"));
        var ropa_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Ropa"))).Value;

        var update_handler = new UpdateCategoryHandler(_db_context, _clock);
        var command = new UpdateCategoryCommand(ropa_id, "comida");

        var result = await update_handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.NameAlreadyExists", result.Error!.Code);
    }

    [Fact]
    public async Task UpdateCategory_SameNameCaseChange_Success()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var category_id = (await create_handler.HandleAsync(new CreateCategoryCommand("comida"))).Value;

        var update_handler = new UpdateCategoryHandler(_db_context, _clock);
        var command = new UpdateCategoryCommand(category_id, "COMIDA");

        var result = await update_handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        var updated = await _db_context.Categories.FindAsync(category_id);
        Assert.NotNull(updated);
        Assert.Equal("COMIDA", updated.Name);
    }

    // --- CU-12: DefineCategoryField ---

    [Fact]
    public async Task DefineCategoryField_ValidData_Success()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var category_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Ropa"))).Value;

        var field_handler = new DefineCategoryFieldHandler(_db_context, _current_user);
        var command = new DefineCategoryFieldCommand(
            category_id,
            "season",
            "Temporada",
            CategoryFieldDataType.Choice,
            IsRequired: true,
            Options: ["Verano", "Invierno"],
            SortOrder: 1);

        var result = await field_handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);

        var field = await _db_context.CategoryFields.FindAsync(result.Value);
        Assert.NotNull(field);
        Assert.Equal("season", field.Key);
        Assert.Equal("Temporada", field.Label);
        Assert.Equal(CategoryFieldDataType.Choice, field.DataType);
        Assert.True(field.IsRequired);
        Assert.Equal(["Verano", "Invierno"], field.Options);
        Assert.Equal(1, field.SortOrder);
    }

    [Fact]
    public async Task DefineCategoryField_CategoryNotFound_FailsNotFound()
    {
        var field_handler = new DefineCategoryFieldHandler(_db_context, _current_user);
        var command = new DefineCategoryFieldCommand(Guid.NewGuid(), "key", "Label", CategoryFieldDataType.Text);

        var result = await field_handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("Category.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task DefineCategoryField_EmptyKey_FailsKeyRequired()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var category_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Ropa"))).Value;

        var field_handler = new DefineCategoryFieldHandler(_db_context, _current_user);
        var command = new DefineCategoryFieldCommand(category_id, "  ", "Label", CategoryFieldDataType.Text);

        var result = await field_handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("CategoryField.KeyRequired", result.Error!.Code);
    }

    [Fact]
    public async Task DefineCategoryField_EmptyLabel_FailsLabelRequired()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var category_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Ropa"))).Value;

        var field_handler = new DefineCategoryFieldHandler(_db_context, _current_user);
        var command = new DefineCategoryFieldCommand(category_id, "brand", "  ", CategoryFieldDataType.Text);

        var result = await field_handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("CategoryField.LabelRequired", result.Error!.Code);
    }

    [Fact]
    public async Task DefineCategoryField_DuplicateKeyInSameCategory_FailsDuplicateKey()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var category_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Ropa"))).Value;

        var field_handler = new DefineCategoryFieldHandler(_db_context, _current_user);
        await field_handler.HandleAsync(new DefineCategoryFieldCommand(category_id, "size", "Talla", CategoryFieldDataType.Text));

        var result = await field_handler.HandleAsync(new DefineCategoryFieldCommand(category_id, "SIZE", "Otra Talla", CategoryFieldDataType.Text));

        Assert.False(result.IsSuccess);
        Assert.Equal("CategoryField.DuplicateKey", result.Error!.Code);
    }

    [Fact]
    public async Task DefineCategoryField_ChoiceWithoutOptions_FailsOptionsRequired()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var category_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Ropa"))).Value;

        var field_handler = new DefineCategoryFieldHandler(_db_context, _current_user);
        var command = new DefineCategoryFieldCommand(category_id, "type", "Tipo", CategoryFieldDataType.Choice, Options: []);

        var result = await field_handler.HandleAsync(command);

        Assert.False(result.IsSuccess);
        Assert.Equal("CategoryField.OptionsRequired", result.Error!.Code);
    }

    // --- CU-13: ListCategories ---

    [Fact]
    public async Task ListCategories_ReturnsCategoriesWithFieldsOrdered()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var ropa_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Ropa"))).Value;
        var comida_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Comida"))).Value;

        var field_handler = new DefineCategoryFieldHandler(_db_context, _current_user);
        await field_handler.HandleAsync(new DefineCategoryFieldCommand(comida_id, "brand", "Marca", CategoryFieldDataType.Text, SortOrder: 0));
        await field_handler.HandleAsync(new DefineCategoryFieldCommand(comida_id, "barcode", "Código de barras", CategoryFieldDataType.Text, SortOrder: 1));

        var list_handler = new ListCategoriesHandler(_db_context);
        var result = await list_handler.HandleAsync(new ListCategoriesQuery(IncludeFields: true));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal("Comida", result.Value[0].Name);
        Assert.Equal(2, result.Value[0].Fields.Count);
        Assert.Equal("brand", result.Value[0].Fields[0].Key);
        Assert.Equal("barcode", result.Value[0].Fields[1].Key);
        Assert.Equal("Ropa", result.Value[1].Name);
        Assert.Empty(result.Value[1].Fields);
    }

    [Fact]
    public async Task ListCategories_WithoutFields_ReturnsCategoriesWithoutFields()
    {
        var create_handler = new CreateCategoryHandler(_db_context, _current_user);
        var comida_id = (await create_handler.HandleAsync(new CreateCategoryCommand("Comida"))).Value;

        var field_handler = new DefineCategoryFieldHandler(_db_context, _current_user);
        await field_handler.HandleAsync(new DefineCategoryFieldCommand(comida_id, "brand", "Marca", CategoryFieldDataType.Text));

        var list_handler = new ListCategoriesHandler(_db_context);
        var result = await list_handler.HandleAsync(new ListCategoriesQuery(IncludeFields: false));

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!);
        Assert.Empty(result.Value![0].Fields);
    }

    [Fact]
    public async Task ListCategories_Empty_ReturnsEmpty()
    {
        var list_handler = new ListCategoriesHandler(_db_context);
        var result = await list_handler.HandleAsync(new ListCategoriesQuery());

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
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
