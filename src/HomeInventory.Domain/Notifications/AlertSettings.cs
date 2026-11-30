using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Notifications;

/// <summary>
/// Umbrales de aviso configurados para un hogar. La fila usa el identificador
/// del hogar como clave, por lo que existe como máximo una configuración por
/// hogar. Los umbrales de artículos y categorías tienen prioridad sobre estos.
/// </summary>
public sealed class AlertSettings : Entity
{
    public const int default_expiry_alert_days = 14;
    public const int default_warranty_alert_days = 14;
    public const int default_loan_due_soon_days = 3;
    public const int minimum_alert_days = 0;
    public const int maximum_alert_days = 365;

    private AlertSettings() : base()
    {
        ExpiryAlertDays = default_expiry_alert_days;
        WarrantyAlertDays = default_warranty_alert_days;
        LoanDueSoonDays = default_loan_due_soon_days;
    }

    private AlertSettings(
        Guid household_id,
        int expiry_alert_days,
        int warranty_alert_days,
        int loan_due_soon_days) : base(household_id, household_id)
    {
        ExpiryAlertDays = expiry_alert_days;
        WarrantyAlertDays = warranty_alert_days;
        LoanDueSoonDays = loan_due_soon_days;
    }

    public int ExpiryAlertDays { get; private set; }

    public int WarrantyAlertDays { get; private set; }

    public int LoanDueSoonDays { get; private set; }

    public static DomainResult<AlertSettings> Create(
        Guid household_id,
        int expiry_alert_days = default_expiry_alert_days,
        int warranty_alert_days = default_warranty_alert_days,
        int loan_due_soon_days = default_loan_due_soon_days)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<AlertSettings>.Failure(
                "AlertSettings.HouseholdRequired",
                "El hogar de la configuración es obligatorio.");
        }

        var validation = Validate(
            expiry_alert_days,
            warranty_alert_days,
            loan_due_soon_days);
        if (!validation.IsSuccess)
        {
            return DomainResult<AlertSettings>.Failure(
                validation.Error!.Code,
                validation.Error.Message);
        }

        return DomainResult<AlertSettings>.Success(new AlertSettings(
            household_id,
            expiry_alert_days,
            warranty_alert_days,
            loan_due_soon_days));
    }

    public DomainResult<AlertSettings> Update(
        int expiry_alert_days,
        int warranty_alert_days,
        int loan_due_soon_days,
        DateTimeOffset occurred_at_utc)
    {
        var validation = Validate(
            expiry_alert_days,
            warranty_alert_days,
            loan_due_soon_days);
        if (!validation.IsSuccess)
        {
            return DomainResult<AlertSettings>.Failure(
                validation.Error!.Code,
                validation.Error.Message);
        }

        ExpiryAlertDays = expiry_alert_days;
        WarrantyAlertDays = warranty_alert_days;
        LoanDueSoonDays = loan_due_soon_days;
        MarkUpdated(occurred_at_utc);
        return DomainResult<AlertSettings>.Success(this);
    }

    private static DomainResult<bool> Validate(
        int expiry_alert_days,
        int warranty_alert_days,
        int loan_due_soon_days)
    {
        if (!IsInRange(expiry_alert_days))
        {
            return DomainResult<bool>.Failure(
                "AlertSettings.ExpiryAlertDaysOutOfRange",
                $"Los días de aviso de vencimiento deben estar entre {minimum_alert_days} y {maximum_alert_days}.");
        }

        if (!IsInRange(warranty_alert_days))
        {
            return DomainResult<bool>.Failure(
                "AlertSettings.WarrantyAlertDaysOutOfRange",
                $"Los días de aviso de garantía deben estar entre {minimum_alert_days} y {maximum_alert_days}.");
        }

        if (!IsInRange(loan_due_soon_days))
        {
            return DomainResult<bool>.Failure(
                "AlertSettings.LoanDueSoonDaysOutOfRange",
                $"Los días de aviso de préstamo deben estar entre {minimum_alert_days} y {maximum_alert_days}.");
        }

        return DomainResult<bool>.Success(true);
    }

    private static bool IsInRange(int days) =>
        days is >= minimum_alert_days and <= maximum_alert_days;
}
