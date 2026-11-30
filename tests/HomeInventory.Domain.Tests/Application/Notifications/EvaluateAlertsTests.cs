using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Domain.Tests.Application.Notifications;

public sealed class EvaluateAlertsTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _household_id = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _db_context;
    private readonly DateOnly _today;

    public EvaluateAlertsTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db_context = new AppDbContext(options, _household_id);
        _db_context.Database.EnsureCreated();

        _clock = new TestClock(new DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero));
        _today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
    }

    public void Dispose()
    {
        _db_context.Dispose();
        _connection.Dispose();
    }

    // --- Vencimientos ---

    [Fact]
    public async Task Evaluate_NoData_ReturnsZeroCounts()
    {
        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(new AlertEvaluationResult(0, 0, 0), result.Value);
        Assert.Empty(await _db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Evaluate_ExpiredLot_CreatesCriticalNotificationWithLocation()
    {
        var home = await AddSpaceAsync(SpaceType.Home, "Casa");
        var room = await AddSpaceAsync(SpaceType.Room, "Cocina", SpaceType.Home, home.Id);
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(
            category.Id,
            room.Id,
            name: "Leche",
            quantity: 2,
            expiry_date: _today.AddDays(-1));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.CreatedCount);
        var notification = await SingleAsync(NotificationType.Expired);
        Assert.Equal(NotificationSeverity.Critical, notification.Severity);
        Assert.Equal(nameof(StockLot), notification.EntityType);
        Assert.Contains("Producto vencido: Leche", notification.Title);
        Assert.Contains("Venció el", notification.Message);
        Assert.Contains("Casa › Cocina", notification.Message);
        Assert.Equal(_household_id, notification.HouseholdId);
        Assert.Null(notification.UserId);
    }

    [Fact]
    public async Task Evaluate_LotExpiringWithinDefaultThreshold_CreatesWarning()
    {
        var category = await AddCategoryAsync(expiry_alert_days: null);
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(category.Id, space.Id, name: "Yogur", expiry_date: _today.AddDays(10));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.CreatedCount);
        var notification = await SingleAsync(NotificationType.ExpiryApproaching);
        Assert.Equal(NotificationSeverity.Warning, notification.Severity);
        Assert.Contains("Vence pronto: Yogur", notification.Title);
        Assert.Contains("Vence el", notification.Message);
    }

    [Fact]
    public async Task Evaluate_LotExpiringBeyondDefaultThreshold_CreatesNothing()
    {
        var category = await AddCategoryAsync(expiry_alert_days: null);
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(category.Id, space.Id, expiry_date: _today.AddDays(20));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
        Assert.Empty(await _db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Evaluate_ExpiryToday_IsApproachingNotExpired()
    {
        var category = await AddCategoryAsync();
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(category.Id, space.Id, expiry_date: _today);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        var notification = Assert.Single(await _db_context.Notifications.AsNoTracking().ToListAsync());
        Assert.Equal(NotificationType.ExpiryApproaching, notification.Type);
    }

    [Fact]
    public async Task Evaluate_ItemOverrideChangesTheExpiryThreshold()
    {
        var category = await AddCategoryAsync(expiry_alert_days: 30);
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(
            category.Id,
            space.Id,
            expiry_date: _today.AddDays(10),
            expiry_alert_days_override: 3);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    [Fact]
    public async Task Evaluate_CategoryThresholdAppliesWhenThereIsNoOverride()
    {
        var category = await AddCategoryAsync(expiry_alert_days: 3);
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(category.Id, space.Id, expiry_date: _today.AddDays(5));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    [Fact]
    public async Task Evaluate_OrphanCategoryFallsBackToTheDefaultThreshold()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(Guid.NewGuid(), space.Id, expiry_date: _today.AddDays(10));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.CreatedCount);
        Assert.Single(await _db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Evaluate_DepletedLotsAndLotsWithoutExpiryAreIgnored()
    {
        var category = await AddCategoryAsync();
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var item = await AddItemAsync(category.Id, space.Id, quantity: 0);
        await AddLotAsync(item.Id, space.Id, 0, _today.AddDays(1));
        await AddLotAsync(item.Id, space.Id, 5, expiry_date: null);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    [Fact]
    public async Task Evaluate_LotWithMissingItemIsIgnored()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddLotAsync(Guid.NewGuid(), space.Id, 1, _today.AddDays(-1));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    // --- Stock ---

    [Fact]
    public async Task Evaluate_OutOfStock_CreatesCriticalNotificationWithUnitAndLocation()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        await AddItemAsync(
            category.Id,
            space.Id,
            name: "Harina",
            unit: UnitOfMeasure.Kilogram,
            minimum_stock: 1,
            quantity: 0);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        var notification = await SingleAsync(NotificationType.OutOfStock);
        Assert.Equal(NotificationSeverity.Critical, notification.Severity);
        Assert.Equal(nameof(Item), notification.EntityType);
        Assert.Contains("Sin stock: Harina", notification.Title);
        Assert.Contains("mínimo 1 kg", notification.Message);
        Assert.Contains("sin ubicación", notification.Message);
    }

    [Fact]
    public async Task Evaluate_LowStock_SumsAllActiveLots()
    {
        var home = await AddSpaceAsync(SpaceType.Home, "Casa");
        var room = await AddSpaceAsync(SpaceType.Room, "Alacena", SpaceType.Home, home.Id);
        var category = await AddCategoryAsync();
        var low = await AddItemAsync(
            category.Id,
            room.Id,
            name: "Arroz",
            minimum_stock: 5,
            quantity: 2);
        await AddLotAsync(low.Id, room.Id, 3);
        await AddItemAsync(
            category.Id,
            room.Id,
            name: "Fideos",
            minimum_stock: 5,
            quantity: 6);
        var enough = await AddItemAsync(
            category.Id,
            room.Id,
            name: "Lentejas",
            minimum_stock: 5,
            quantity: 4);
        await AddLotAsync(enough.Id, room.Id, 2);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.CreatedCount);
        var notification = await SingleAsync(NotificationType.LowStock);
        Assert.Equal(NotificationSeverity.Warning, notification.Severity);
        Assert.Contains("Stock bajo: Arroz", notification.Title);
        Assert.Contains("Quedan 5 unidad", notification.Message);
        Assert.Contains("mínimo 5 unidad", notification.Message);
        Assert.Contains("Casa › Alacena", notification.Message);
    }

    [Fact]
    public async Task Evaluate_ItemWithoutMinimumStock_DoesNotGenerateStockAlerts()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        await AddItemAsync(category.Id, space.Id, minimum_stock: 0, quantity: 0);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    [Fact]
    public async Task Evaluate_StockAboveMinimum_DoesNotAlert()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        await AddItemAsync(category.Id, space.Id, minimum_stock: 5, quantity: 6);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    [Fact]
    public async Task Evaluate_EveryUnitGetsItsLabelInTheMessage()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        (string Name, UnitOfMeasure Unit, string Label)[] units =
        [
            ("Unidad", UnitOfMeasure.Unit, "unidad"),
            ("Kilogramo", UnitOfMeasure.Kilogram, "kg"),
            ("Gramo", UnitOfMeasure.Gram, "g"),
            ("Litro", UnitOfMeasure.Liter, "L"),
            ("Mililitro", UnitOfMeasure.Milliliter, "ml"),
            ("Paquete", UnitOfMeasure.Package, "paquete")
        ];

        foreach (var (name, unit, _) in units)
        {
            await AddItemAsync(category.Id, space.Id, name, unit, minimum_stock: 1, quantity: 0);
        }

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(units.Length, result.Value!.CreatedCount);
        var notifications = await _db_context.Notifications.AsNoTracking()
            .Where(notification => notification.Type == NotificationType.OutOfStock)
            .ToListAsync();
        foreach (var (name, _, label) in units)
        {
            var notification = Assert.Single(
                notifications,
                candidate => candidate.Title == $"Sin stock: {name}");
            Assert.Contains($"mínimo 1 {label}", notification.Message);
        }
    }

    [Fact]
    public async Task Evaluate_UnknownUnitValue_FallsBackToItsName()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, minimum_stock: 1, quantity: 0);
        item.Update(
            "Raro",
            string.Empty,
            (UnitOfMeasure)99,
            1,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            [],
            string.Empty,
            new Dictionary<string, string>(),
            _clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        var notification = await SingleAsync(NotificationType.OutOfStock);
        Assert.Contains("mínimo 1 99", notification.Message);
    }

    // --- Garantías ---

    [Fact]
    public async Task Evaluate_WarrantyWithinThreshold_CreatesInfoNotification()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(
            category.Id,
            space.Id,
            name: "Licuadora",
            warranty_until: _today.AddDays(10));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        var notification = await SingleAsync(NotificationType.WarrantyExpiring);
        Assert.Equal(NotificationSeverity.Info, notification.Severity);
        Assert.Equal(nameof(Item), notification.EntityType);
        Assert.Equal(item.Id, notification.EntityId);
        Assert.Contains("Garantía por vencer: Licuadora", notification.Title);
        Assert.Contains("La garantía vence el", notification.Message);
    }

    [Fact]
    public async Task Evaluate_WarrantyToday_StillAlerts()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        await AddItemAsync(category.Id, space.Id, warranty_until: _today);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Single(await _db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Evaluate_WarrantyOutsideThresholdOrPast_DoesNotAlert()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        await AddItemAsync(category.Id, space.Id, name: "Lejana", warranty_until: _today.AddDays(15));
        await AddItemAsync(category.Id, space.Id, name: "Vencida", warranty_until: _today.AddDays(-1));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    // --- Préstamos ---

    [Fact]
    public async Task Evaluate_OverdueLoan_CreatesWarningNotification()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, name: "Taladro", quantity: 1);
        var loan = await AddLoanAsync(item.Id, "Ana", _today.AddDays(-2));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        var notification = await SingleAsync(NotificationType.LoanOverdue);
        Assert.Equal(NotificationSeverity.Warning, notification.Severity);
        Assert.Equal(nameof(Loan), notification.EntityType);
        Assert.Equal(loan.Id, notification.EntityId);
        Assert.Contains("Préstamo vencido: Taladro", notification.Title);
        Assert.Contains("Prestado a Ana", notification.Message);
        Assert.Contains("debía devolverse el", notification.Message);
    }

    [Fact]
    public async Task Evaluate_LoanDueSoon_CreatesInfoNotification()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, name: "Escalera", quantity: 1);
        await AddLoanAsync(item.Id, "Luis", _today.AddDays(2));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        var notification = await SingleAsync(NotificationType.LoanDueSoon);
        Assert.Equal(NotificationSeverity.Info, notification.Severity);
        Assert.Contains("Devolución próxima: Escalera", notification.Title);
        Assert.Contains("Prestado a Luis", notification.Message);
    }

    [Fact]
    public async Task Evaluate_LoanDueToday_IsDueSoon()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, quantity: 1);
        await AddLoanAsync(item.Id, "Luis", _today);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Single(await _db_context.Notifications.AsNoTracking().ToListAsync());
        await SingleAsync(NotificationType.LoanDueSoon);
    }

    [Fact]
    public async Task Evaluate_LoanBeyondThreshold_DoesNotAlert()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, quantity: 1);
        await AddLoanAsync(item.Id, "Luis", _today.AddDays(4));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    [Fact]
    public async Task Evaluate_ReturnedLoan_IsIgnored()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, quantity: 1);
        var loan = await AddLoanAsync(item.Id, "Luis", _today.AddDays(-2));
        loan.Return(_clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    [Fact]
    public async Task Evaluate_LoanWithoutKnownContact_UsesTheFallbackName()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, quantity: 1);
        var loan = Loan.Create(
            _household_id,
            item.Id,
            item.Id,
            Guid.NewGuid(),
            1,
            _today.AddDays(-1),
            _clock.UtcNow.AddDays(-10)).Value!;
        await _db_context.Loans.AddAsync(loan);
        await _db_context.SaveChangesAsync();

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        var notification = await SingleAsync(NotificationType.LoanOverdue);
        Assert.Contains("Prestado a un contacto", notification.Message);
    }

    [Fact]
    public async Task Evaluate_LoanWithMissingItemIsIgnored()
    {
        var loan = Loan.Create(
            _household_id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            _today.AddDays(-1),
            _clock.UtcNow.AddDays(-10)).Value!;
        await _db_context.Loans.AddAsync(loan);
        await _db_context.SaveChangesAsync();

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    // --- Umbrales del hogar ---

    [Fact]
    public async Task Evaluate_HouseholdExpiryThresholdAppliesWhenTheCategoryHasNoValue()
    {
        await AddSettingsAsync(expiry_alert_days: 5);
        var category = await AddCategoryAsync(expiry_alert_days: null);
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(
            category.Id,
            space.Id,
            name: "Cerca",
            expiry_date: _today.AddDays(3));
        await AddItemAsync(
            category.Id,
            space.Id,
            name: "Lejos",
            expiry_date: _today.AddDays(10));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.CreatedCount);
        var notification = await SingleAsync(NotificationType.ExpiryApproaching);
        Assert.Contains("Cerca", notification.Title);
    }

    [Fact]
    public async Task Evaluate_CategoryThresholdOverridesTheHouseholdValue()
    {
        await AddSettingsAsync(expiry_alert_days: 30);
        var category = await AddCategoryAsync(expiry_alert_days: 3);
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(category.Id, space.Id, expiry_date: _today.AddDays(5));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    [Fact]
    public async Task Evaluate_ItemThresholdOverridesCategoryAndHousehold()
    {
        await AddSettingsAsync(expiry_alert_days: 30);
        var category = await AddCategoryAsync(expiry_alert_days: 20);
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(
            category.Id,
            space.Id,
            expiry_date: _today.AddDays(5),
            expiry_alert_days_override: 2);

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.CreatedCount);
    }

    [Fact]
    public async Task Evaluate_HouseholdWarrantyThresholdApplies()
    {
        await AddSettingsAsync(warranty_alert_days: 5);
        var category = await AddCategoryAsync();
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        await AddItemAsync(
            category.Id,
            space.Id,
            name: "Cerca",
            warranty_until: _today.AddDays(3));
        await AddItemAsync(
            category.Id,
            space.Id,
            name: "Lejos",
            warranty_until: _today.AddDays(10));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.CreatedCount);
        var notification = await SingleAsync(NotificationType.WarrantyExpiring);
        Assert.Contains("Cerca", notification.Title);
    }

    [Fact]
    public async Task Evaluate_HouseholdLoanDueSoonThresholdApplies()
    {
        await AddSettingsAsync(loan_due_soon_days: 1);
        var category = await AddCategoryAsync();
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var near = await AddItemAsync(category.Id, space.Id, name: "Cerca", quantity: 1);
        var far = await AddItemAsync(category.Id, space.Id, name: "Lejos", quantity: 1);
        await AddLoanAsync(near.Id, "Ana", _today.AddDays(1));
        await AddLoanAsync(far.Id, "Luis", _today.AddDays(2));

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.CreatedCount);
        var notification = await SingleAsync(NotificationType.LoanDueSoon);
        Assert.Contains("Cerca", notification.Title);
    }

    // --- Deduplicación, resolución y reapertura ---

    [Fact]
    public async Task Evaluate_SecondRun_DoesNotDuplicateNotifications()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        await AddItemAsync(category.Id, space.Id, minimum_stock: 5, quantity: 1);

        var first = await EvaluateAsync();
        var second = await EvaluateAsync();

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(1, first.Value!.CreatedCount);
        Assert.Equal(new AlertEvaluationResult(0, 0, 0), second.Value);
        Assert.Single(await _db_context.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Evaluate_WhenConditionDisappears_ResolvesTheNotification()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, minimum_stock: 5, quantity: 1);

        await EvaluateAsync();
        var lot = await _db_context.StockLots.FirstAsync(candidate => candidate.ItemId == item.Id);
        lot.Adjust(10, _clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(new AlertEvaluationResult(0, 0, 1), result.Value);
        var notification = await SingleAsync(NotificationType.LowStock);
        Assert.True(notification.IsResolved);
        Assert.False(notification.IsVisibleAt(_clock.UtcNow));
    }

    [Fact]
    public async Task Evaluate_WhenConditionReturns_ReopensTheResolvedNotification()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, minimum_stock: 5, quantity: 1);

        await EvaluateAsync();
        var lot = await _db_context.StockLots.FirstAsync(candidate => candidate.ItemId == item.Id);
        lot.Adjust(-lot.Quantity, _clock.UtcNow);
        await _db_context.SaveChangesAsync();
        await EvaluateAsync();

        var out_of_stock = await _db_context.Notifications
            .SingleAsync(candidate => candidate.Type == NotificationType.OutOfStock);
        out_of_stock.MarkAsRead(_clock.UtcNow);
        await _db_context.SaveChangesAsync();

        lot = await _db_context.StockLots.FirstAsync(candidate => candidate.ItemId == item.Id);
        lot.Adjust(2, _clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(new AlertEvaluationResult(0, 1, 1), result.Value);
        Assert.Equal(1, result.Value!.ReopenedCount);
        Assert.Equal(0, result.Value.CreatedCount);
        Assert.Equal(1, result.Value.ResolvedCount);
        var low_stock = await SingleAsync(NotificationType.LowStock);
        Assert.False(low_stock.IsResolved);
        Assert.False(low_stock.IsRead);
        Assert.True(low_stock.IsVisibleAt(_clock.UtcNow));
    }

    [Fact]
    public async Task Evaluate_DismissedNotification_IsKeptAndNotDuplicated()
    {
        var space = await AddSpaceAsync(SpaceType.Home, "Casa");
        var category = await AddCategoryAsync();
        var item = await AddItemAsync(category.Id, space.Id, minimum_stock: 5, quantity: 1);

        await EvaluateAsync();
        var notification = await _db_context.Notifications
            .SingleAsync(candidate => candidate.Type == NotificationType.LowStock);
        notification.Dismiss(_clock.UtcNow);
        await _db_context.SaveChangesAsync();

        var lot = await _db_context.StockLots.FirstAsync(candidate => candidate.ItemId == item.Id);
        lot.Adjust(-lot.Quantity, _clock.UtcNow);
        await _db_context.SaveChangesAsync();
        var without_condition = await EvaluateAsync();

        lot = await _db_context.StockLots.FirstAsync(candidate => candidate.ItemId == item.Id);
        lot.Adjust(2, _clock.UtcNow);
        await _db_context.SaveChangesAsync();
        var with_condition = await EvaluateAsync();

        Assert.True(without_condition.IsSuccess);
        Assert.Equal(0, without_condition.Value!.ResolvedCount);
        Assert.True(with_condition.IsSuccess);
        Assert.Equal(0, with_condition.Value!.CreatedCount);
        var dismissed = await SingleAsync(NotificationType.LowStock);
        Assert.True(dismissed.IsDismissed);
        Assert.False(dismissed.IsResolved);
    }

    [Fact]
    public async Task Evaluate_ChangedByOther_IsNeverResolvedAutomatically()
    {
        var notification = Notification.Create(
            _household_id,
            NotificationType.ChangedByOther,
            NotificationSeverity.Info,
            "Cambios de otro usuario",
            "Otro usuario modificó un artículo.",
            "Item",
            Guid.NewGuid(),
            "changed-by-other:item:cualquiera").Value!;
        await _db_context.Notifications.AddAsync(notification);
        await _db_context.SaveChangesAsync();

        var result = await EvaluateAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.ResolvedCount);
        var stored = await SingleAsync(NotificationType.ChangedByOther);
        Assert.False(stored.IsResolved);
    }

    private async Task<Result<AlertEvaluationResult>> EvaluateAsync()
    {
        var handler = new EvaluateAlertsHandler(_db_context, _clock);
        return await handler.HandleAsync();
    }

    private async Task<Notification> SingleAsync(NotificationType type)
    {
        var notifications = await _db_context.Notifications.AsNoTracking()
            .Where(notification => notification.Type == type)
            .ToListAsync();
        return Assert.Single(notifications);
    }

    private async Task<Space> AddSpaceAsync(
        SpaceType type,
        string name,
        SpaceType? parent_type = null,
        Guid? parent_id = null)
    {
        var space = Space.Create(_household_id, type, name, parent_type, parent_id).Value!;
        await _db_context.Spaces.AddAsync(space);
        await _db_context.SaveChangesAsync();
        return space;
    }

    private async Task AddSettingsAsync(
        int expiry_alert_days = AlertSettings.default_expiry_alert_days,
        int warranty_alert_days = AlertSettings.default_warranty_alert_days,
        int loan_due_soon_days = AlertSettings.default_loan_due_soon_days)
    {
        var settings = AlertSettings.Create(
            _household_id,
            expiry_alert_days,
            warranty_alert_days,
            loan_due_soon_days).Value!;
        await _db_context.AlertSettings.AddAsync(settings);
        await _db_context.SaveChangesAsync();
    }

    private async Task<Category> AddCategoryAsync(
        string name = "Comida",
        int? expiry_alert_days = 14)
    {
        var category = Category.Create(
            _household_id,
            name,
            "box",
            "#4F8CFF",
            false,
            expiry_alert_days).Value!;
        await _db_context.Categories.AddAsync(category);
        await _db_context.SaveChangesAsync();
        return category;
    }

    private async Task<Item> AddItemAsync(
        Guid category_id,
        Guid space_id,
        string name = "Arroz",
        UnitOfMeasure unit = UnitOfMeasure.Unit,
        decimal minimum_stock = 0,
        decimal quantity = 1,
        DateOnly? expiry_date = null,
        int? expiry_alert_days_override = null,
        DateOnly? warranty_until = null)
    {
        var creation = Item.Create(
            _household_id,
            category_id,
            name,
            string.Empty,
            unit,
            minimum_stock,
            space_id,
            quantity,
            expiry_date,
            null,
            null,
            null).Value!;
        var item = creation.Item;

        if (expiry_alert_days_override is not null || warranty_until is not null)
        {
            item.Update(
                name,
                string.Empty,
                unit,
                minimum_stock,
                null,
                null,
                expiry_alert_days_override,
                null,
                null,
                warranty_until,
                null,
                [],
                string.Empty,
                new Dictionary<string, string>(),
                _clock.UtcNow);
        }

        await _db_context.Items.AddAsync(item);
        await _db_context.StockLots.AddAsync(creation.FirstLot);
        await _db_context.SaveChangesAsync();
        return item;
    }

    private async Task<StockLot> AddLotAsync(
        Guid item_id,
        Guid space_id,
        decimal quantity,
        DateOnly? expiry_date = null)
    {
        var lot = StockLot.Create(
            _household_id,
            item_id,
            space_id,
            quantity,
            expiry_date,
            _clock.UtcNow).Value!;
        await _db_context.StockLots.AddAsync(lot);
        await _db_context.SaveChangesAsync();
        return lot;
    }

    private async Task<Loan> AddLoanAsync(Guid item_id, string contact_name, DateOnly expected_return_date)
    {
        var contact = Contact.Create(_household_id, contact_name).Value!;
        await _db_context.Contacts.AddAsync(contact);
        await _db_context.SaveChangesAsync();

        var loan = Loan.Create(
            _household_id,
            item_id,
            item_id,
            contact.Id,
            1,
            expected_return_date,
            _clock.UtcNow.AddDays(-30)).Value!;
        await _db_context.Loans.AddAsync(loan);
        await _db_context.SaveChangesAsync();
        return loan;
    }

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; set; }
    }
}
