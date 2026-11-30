using HomeInventory.Domain.Notifications;

namespace HomeInventory.Domain.Tests.Notifications;

public sealed class AlertSettingsTests
{
    private static readonly Guid household_id =
        Guid.Parse("0199d5c0-8f8b-7f9f-bf25-000000000201");
    private static readonly DateTimeOffset now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithoutValues_UsesTheDefaults()
    {
        var result = AlertSettings.Create(household_id);

        Assert.True(result.IsSuccess);
        var settings = result.Value!;
        Assert.Equal(household_id, settings.Id);
        Assert.Equal(household_id, settings.HouseholdId);
        Assert.Equal(AlertSettings.default_expiry_alert_days, settings.ExpiryAlertDays);
        Assert.Equal(AlertSettings.default_warranty_alert_days, settings.WarrantyAlertDays);
        Assert.Equal(AlertSettings.default_loan_due_soon_days, settings.LoanDueSoonDays);
        Assert.Equal(1, settings.Version);
        Assert.Null(settings.DeletedAtUtc);
    }

    [Fact]
    public void Create_WithValues_StoresThem()
    {
        var result = AlertSettings.Create(household_id, 30, 60, 7);

        Assert.True(result.IsSuccess);
        var settings = result.Value!;
        Assert.Equal(30, settings.ExpiryAlertDays);
        Assert.Equal(60, settings.WarrantyAlertDays);
        Assert.Equal(7, settings.LoanDueSoonDays);
    }

    [Fact]
    public void Create_WithEmptyHousehold_Fails()
    {
        var result = AlertSettings.Create(Guid.Empty);

        Assert.False(result.IsSuccess);
        Assert.Equal("AlertSettings.HouseholdRequired", result.Error!.Code);
    }

    [Theory]
    [InlineData(-1, 14, 3, "AlertSettings.ExpiryAlertDaysOutOfRange")]
    [InlineData(366, 14, 3, "AlertSettings.ExpiryAlertDaysOutOfRange")]
    [InlineData(14, -1, 3, "AlertSettings.WarrantyAlertDaysOutOfRange")]
    [InlineData(14, 366, 3, "AlertSettings.WarrantyAlertDaysOutOfRange")]
    [InlineData(14, 14, -1, "AlertSettings.LoanDueSoonDaysOutOfRange")]
    [InlineData(14, 14, 366, "AlertSettings.LoanDueSoonDaysOutOfRange")]
    public void Create_WithOutOfRangeDays_Fails(
        int expiry_alert_days,
        int warranty_alert_days,
        int loan_due_soon_days,
        string expected_code)
    {
        var result = AlertSettings.Create(
            household_id,
            expiry_alert_days,
            warranty_alert_days,
            loan_due_soon_days);

        Assert.False(result.IsSuccess);
        Assert.Equal(expected_code, result.Error!.Code);
    }

    [Fact]
    public void Create_WithBoundaryValues_Succeeds()
    {
        var result = AlertSettings.Create(household_id, 0, 365, 0);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.ExpiryAlertDays);
        Assert.Equal(365, result.Value.WarrantyAlertDays);
        Assert.Equal(0, result.Value.LoanDueSoonDays);
    }

    [Fact]
    public void Update_WithValidValues_ChangesThemAndBumpsTheVersion()
    {
        var settings = AlertSettings.Create(household_id).Value!;

        var result = settings.Update(30, 60, 7, now);

        Assert.True(result.IsSuccess);
        Assert.Equal(30, settings.ExpiryAlertDays);
        Assert.Equal(60, settings.WarrantyAlertDays);
        Assert.Equal(7, settings.LoanDueSoonDays);
        Assert.Equal(now, settings.UpdatedAtUtc);
        Assert.Equal(2, settings.Version);
    }

    [Fact]
    public void Update_WithOutOfRangeValue_KeepsThePreviousValues()
    {
        var settings = AlertSettings.Create(household_id, 20, 30, 5).Value!;

        var result = settings.Update(400, 60, 7, now);

        Assert.False(result.IsSuccess);
        Assert.Equal("AlertSettings.ExpiryAlertDaysOutOfRange", result.Error!.Code);
        Assert.Equal(20, settings.ExpiryAlertDays);
        Assert.Equal(30, settings.WarrantyAlertDays);
        Assert.Equal(5, settings.LoanDueSoonDays);
        Assert.Equal(1, settings.Version);
    }
}
