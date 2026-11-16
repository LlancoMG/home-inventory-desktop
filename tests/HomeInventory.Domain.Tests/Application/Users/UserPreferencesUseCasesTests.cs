using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Users;

public sealed class UserPreferencesUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public UserPreferencesUseCasesTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db_context = new AppDbContext(options, _household_id, _user_id);
        _db_context.Database.EnsureCreated();
        _db_context.Households.Add(Household.Create(_household_id, "Mi hogar").Value!);
        _db_context.SaveChanges();

        _current_user = new CurrentUser(_user_id, _household_id);
        _clock = new TestClock(new DateTimeOffset(2026, 10, 28, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task GetPreferences_WithoutRow_ReturnsDefaults()
    {
        var handler = new GetPreferencesHandler(_db_context, _current_user);

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(ThemeMode.Dark, result.Value!.Theme);
        Assert.Equal("es", result.Value.Language);
        Assert.Equal(UnitOfMeasure.Unit, result.Value.DefaultUnit);
        Assert.Empty(await _db_context.UserPreferences.ToListAsync());
    }

    [Fact]
    public async Task GetPreferences_WithoutAuthenticatedUser_ReturnsUnauthorized()
    {
        var handler = new GetPreferencesHandler(
            _db_context,
            new CurrentUser(Guid.Empty, _household_id));

        var result = await handler.HandleAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal("User.NotAuthenticated", result.Error!.Code);
    }

    [Fact]
    public async Task UpdatePreferences_CreatesAndPersistsRow()
    {
        var handler = new UpdatePreferencesHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new UpdatePreferencesCommand(
            ThemeMode.Light,
            "EN",
            UnitOfMeasure.Kilogram));

        Assert.True(result.IsSuccess);
        Assert.Equal(ThemeMode.Light, result.Value!.Theme);
        Assert.Equal("en", result.Value.Language);
        Assert.Equal(UnitOfMeasure.Kilogram, result.Value.DefaultUnit);
        var stored = await _db_context.UserPreferences.SingleAsync();
        Assert.Equal(_user_id, stored.UserId);
        Assert.Equal(ThemeMode.Light, stored.Theme);
        Assert.Equal("en", stored.Language);
        Assert.Equal(UnitOfMeasure.Kilogram, stored.DefaultUnit);
        Assert.Equal(_user_id, stored.CreatedByUserId);
    }

    [Fact]
    public async Task UpdatePreferences_UpdatesExistingRow()
    {
        var handler = new UpdatePreferencesHandler(_db_context, _current_user, _clock);
        await handler.HandleAsync(new UpdatePreferencesCommand(
            ThemeMode.Light,
            "es",
            UnitOfMeasure.Unit));

        var result = await handler.HandleAsync(new UpdatePreferencesCommand(
            ThemeMode.Dark,
            "en",
            UnitOfMeasure.Liter));

        Assert.True(result.IsSuccess);
        Assert.Single(await _db_context.UserPreferences.ToListAsync());
        var stored = await _db_context.UserPreferences.SingleAsync();
        Assert.Equal(ThemeMode.Dark, stored.Theme);
        Assert.Equal("en", stored.Language);
        Assert.Equal(UnitOfMeasure.Liter, stored.DefaultUnit);
        Assert.Equal(2, stored.Version);
        Assert.Equal(_user_id, stored.CreatedByUserId);
        Assert.Equal(_user_id, stored.UpdatedByUserId);
    }

    [Fact]
    public async Task UpdatePreferences_WithInvalidValues_FailsWithoutCreatingRow()
    {
        var handler = new UpdatePreferencesHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new UpdatePreferencesCommand(
            ThemeMode.Dark,
            " ",
            UnitOfMeasure.Unit));

        Assert.False(result.IsSuccess);
        Assert.Equal("UserPreference.LanguageRequired", result.Error!.Code);
        Assert.Empty(await _db_context.UserPreferences.ToListAsync());
    }

    [Fact]
    public async Task UpdatePreferences_WithoutAuthenticatedUser_ReturnsUnauthorized()
    {
        var handler = new UpdatePreferencesHandler(
            _db_context,
            new CurrentUser(Guid.Empty, _household_id),
            _clock);

        var result = await handler.HandleAsync(new UpdatePreferencesCommand(
            ThemeMode.Dark,
            "es",
            UnitOfMeasure.Unit));

        Assert.False(result.IsSuccess);
        Assert.Equal("User.NotAuthenticated", result.Error!.Code);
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
