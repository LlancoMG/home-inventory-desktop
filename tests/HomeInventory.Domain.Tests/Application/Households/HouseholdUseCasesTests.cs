using HomeInventory.Application.Common;
using HomeInventory.Application.Households;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Households;

public sealed class HouseholdUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public HouseholdUseCasesTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db_context = new AppDbContext(options, _household_id);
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
    public async Task GetHousehold_ReturnsConfiguredSettings()
    {
        var handler = new GetHouseholdHandler(_db_context, _current_user);

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(_household_id, result.Value!.Id);
        Assert.Equal("Mi hogar", result.Value.Name);
        Assert.Equal(Household.default_max_accounts, result.Value.MaxAccounts);
    }

    [Fact]
    public async Task GetHousehold_WithoutRow_ReturnsNotFound()
    {
        var handler = new GetHouseholdHandler(
            _db_context,
            new CurrentUser(_user_id, Guid.NewGuid()));

        var result = await handler.HandleAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal("Household.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task UpdateHousehold_ChangesNameAndLimit()
    {
        var handler = new UpdateHouseholdHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new UpdateHouseholdCommand("Casa de Ana", 8));

        Assert.True(result.IsSuccess);
        Assert.Equal("Casa de Ana", result.Value!.Name);
        Assert.Equal(8, result.Value.MaxAccounts);
        var stored = await _db_context.Households.SingleAsync();
        Assert.Equal("Casa de Ana", stored.Name);
        Assert.Equal(8, stored.MaxAccounts);
    }

    [Fact]
    public async Task UpdateHousehold_RejectsLimitBelowMemberCount()
    {
        _db_context.UserAccounts.Add(CreateUser("ana", "Ana"));
        _db_context.UserAccounts.Add(CreateUser("beto", "Beto"));
        await _db_context.SaveChangesAsync();
        var handler = new UpdateHouseholdHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new UpdateHouseholdCommand("Mi hogar", 1));

        Assert.False(result.IsSuccess);
        Assert.Equal("Household.MaxAccountsBelowMembers", result.Error!.Code);
        Assert.Equal(Household.default_max_accounts, (await _db_context.Households.SingleAsync()).MaxAccounts);
    }

    [Fact]
    public async Task UpdateHousehold_WithoutRow_ReturnsNotFound()
    {
        var handler = new UpdateHouseholdHandler(
            _db_context,
            new CurrentUser(_user_id, Guid.NewGuid()),
            _clock);

        var result = await handler.HandleAsync(new UpdateHouseholdCommand("Mi hogar", 5));

        Assert.False(result.IsSuccess);
        Assert.Equal("Household.NotFound", result.Error!.Code);
    }

    [Fact]
    public async Task ListHouseholdMembers_ReturnsMembersAndLockoutState()
    {
        var ana = CreateUser("ana", "Ana");
        var beto = CreateUser("beto", "Beto");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            beto.RecordFailedLogin(_clock.UtcNow, 5, TimeSpan.FromMinutes(15));
        }

        _db_context.UserAccounts.AddRange(ana, beto);
        await _db_context.SaveChangesAsync();
        var handler = new ListHouseholdMembersHandler(_db_context, _clock);

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal("Ana", result.Value[0].DisplayName);
        Assert.False(result.Value[0].IsLockedOut);
        Assert.Equal("Beto", result.Value[1].DisplayName);
        Assert.True(result.Value[1].IsLockedOut);
    }

    private UserAccount CreateUser(string username, string display_name) =>
        UserAccount.Create(_household_id, username, display_name, "hash", _clock.UtcNow).Value!;

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; }
    }
}
