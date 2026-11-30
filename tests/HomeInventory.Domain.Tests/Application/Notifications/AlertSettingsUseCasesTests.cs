using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Notifications;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Notifications;

public sealed class AlertSettingsUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly Guid _user_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly CurrentUser _current_user;

    public AlertSettingsUseCasesTests()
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
        _clock = new TestClock(new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task GetAlertSettings_WithoutRow_ReturnsDefaultsAndDoesNotCreateIt()
    {
        var handler = new GetAlertSettingsHandler(_db_context, _current_user);

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(AlertSettings.default_expiry_alert_days, result.Value!.ExpiryAlertDays);
        Assert.Equal(AlertSettings.default_warranty_alert_days, result.Value.WarrantyAlertDays);
        Assert.Equal(AlertSettings.default_loan_due_soon_days, result.Value.LoanDueSoonDays);
        Assert.Empty(await _db_context.AlertSettings.ToListAsync());
    }

    [Fact]
    public async Task GetAlertSettings_WithRow_ReturnsTheStoredValues()
    {
        _db_context.AlertSettings.Add(
            AlertSettings.Create(_household_id, 30, 60, 7).Value!);
        await _db_context.SaveChangesAsync();
        var handler = new GetAlertSettingsHandler(_db_context, _current_user);

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(new AlertSettingsDto(30, 60, 7), result.Value);
    }

    [Fact]
    public async Task GetAlertSettings_WithoutAuthenticatedUser_ReturnsUnauthorized()
    {
        var handler = new GetAlertSettingsHandler(
            _db_context,
            new CurrentUser(Guid.Empty, _household_id));

        var result = await handler.HandleAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal("AlertSettings.NotAuthenticated", result.Error!.Code);
    }

    [Fact]
    public async Task UpdateAlertSettings_CreatesAndPersistsTheRow()
    {
        var handler = new UpdateAlertSettingsHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new UpdateAlertSettingsCommand(30, 60, 7));

        Assert.True(result.IsSuccess);
        Assert.Equal(new AlertSettingsDto(30, 60, 7), result.Value);
        var stored = await _db_context.AlertSettings.SingleAsync();
        Assert.Equal(_household_id, stored.Id);
        Assert.Equal(_household_id, stored.HouseholdId);
        Assert.Equal(30, stored.ExpiryAlertDays);
        Assert.Equal(60, stored.WarrantyAlertDays);
        Assert.Equal(7, stored.LoanDueSoonDays);
        Assert.Equal(_user_id, stored.CreatedByUserId);
    }

    [Fact]
    public async Task UpdateAlertSettings_UpdatesTheExistingRow()
    {
        var handler = new UpdateAlertSettingsHandler(_db_context, _current_user, _clock);
        await handler.HandleAsync(new UpdateAlertSettingsCommand(30, 60, 7));

        var result = await handler.HandleAsync(new UpdateAlertSettingsCommand(10, 20, 1));

        Assert.True(result.IsSuccess);
        Assert.Single(await _db_context.AlertSettings.ToListAsync());
        var stored = await _db_context.AlertSettings.SingleAsync();
        Assert.Equal(10, stored.ExpiryAlertDays);
        Assert.Equal(20, stored.WarrantyAlertDays);
        Assert.Equal(1, stored.LoanDueSoonDays);
        Assert.Equal(2, stored.Version);
        Assert.Equal(_user_id, stored.UpdatedByUserId);
    }

    [Theory]
    [InlineData(-1, 14, 3, "AlertSettings.ExpiryAlertDaysOutOfRange")]
    [InlineData(14, 366, 3, "AlertSettings.WarrantyAlertDaysOutOfRange")]
    [InlineData(14, 14, -1, "AlertSettings.LoanDueSoonDaysOutOfRange")]
    public async Task UpdateAlertSettings_WithInvalidValues_FailsWithoutCreatingRow(
        int expiry_alert_days,
        int warranty_alert_days,
        int loan_due_soon_days,
        string expected_code)
    {
        var handler = new UpdateAlertSettingsHandler(_db_context, _current_user, _clock);

        var result = await handler.HandleAsync(new UpdateAlertSettingsCommand(
            expiry_alert_days,
            warranty_alert_days,
            loan_due_soon_days));

        Assert.False(result.IsSuccess);
        Assert.Equal(expected_code, result.Error!.Code);
        Assert.Empty(await _db_context.AlertSettings.ToListAsync());
    }

    [Fact]
    public async Task UpdateAlertSettings_ExistingRowWithInvalidValues_KeepsThePreviousOnes()
    {
        var handler = new UpdateAlertSettingsHandler(_db_context, _current_user, _clock);
        await handler.HandleAsync(new UpdateAlertSettingsCommand(30, 60, 7));

        var result = await handler.HandleAsync(new UpdateAlertSettingsCommand(10, 400, 1));

        Assert.False(result.IsSuccess);
        Assert.Equal("AlertSettings.WarrantyAlertDaysOutOfRange", result.Error!.Code);
        var stored = await _db_context.AlertSettings.SingleAsync();
        Assert.Equal(30, stored.ExpiryAlertDays);
        Assert.Equal(60, stored.WarrantyAlertDays);
        Assert.Equal(7, stored.LoanDueSoonDays);
        Assert.Equal(1, stored.Version);
    }

    [Fact]
    public async Task UpdateAlertSettings_WithoutAuthenticatedUser_ReturnsUnauthorized()
    {
        var handler = new UpdateAlertSettingsHandler(
            _db_context,
            new CurrentUser(Guid.Empty, _household_id),
            _clock);

        var result = await handler.HandleAsync(new UpdateAlertSettingsCommand(30, 60, 7));

        Assert.False(result.IsSuccess);
        Assert.Equal("AlertSettings.NotAuthenticated", result.Error!.Code);
        Assert.Empty(await _db_context.AlertSettings.ToListAsync());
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
