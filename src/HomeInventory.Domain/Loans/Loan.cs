using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Loans;

/// <summary>
/// Estado del préstamo. `Overdue` no se guarda: se deduce al consultar si la
/// fecha prevista de devolución ya pasó.
/// </summary>
public enum LoanStatus
{
    Open,
    Returned,
    Overdue
}

/// <summary>Préstamo de una cantidad de un lote a un contacto.</summary>
public sealed class Loan : Entity
{
    private Loan() : base()
    {
        Notes = null;
    }

    private Loan(
        Guid household_id,
        Guid item_id,
        Guid lot_id,
        Guid contact_id,
        decimal quantity,
        DateOnly expected_return_date,
        DateTimeOffset loaned_at_utc,
        string? notes) : base(household_id)
    {
        ItemId = item_id;
        LotId = lot_id;
        ContactId = contact_id;
        Quantity = quantity;
        ExpectedReturnDate = expected_return_date;
        LoanedAtUtc = loaned_at_utc;
        Status = LoanStatus.Open;
        Notes = Normalize(notes);
    }

    public Guid ItemId { get; private set; }

    public Guid LotId { get; private set; }

    public Guid ContactId { get; private set; }

    public decimal Quantity { get; private set; }

    public DateTimeOffset LoanedAtUtc { get; private set; }

    public DateOnly ExpectedReturnDate { get; private set; }

    public DateTimeOffset? ReturnedAtUtc { get; private set; }

    public LoanStatus Status { get; private set; }

    public string? Notes { get; private set; }

    public static DomainResult<Loan> Create(
        Guid household_id,
        Guid item_id,
        Guid lot_id,
        Guid contact_id,
        decimal quantity,
        DateOnly expected_return_date,
        DateTimeOffset loaned_at_utc,
        string? notes = null)
    {
        if (household_id == Guid.Empty || item_id == Guid.Empty || lot_id == Guid.Empty || contact_id == Guid.Empty)
        {
            return DomainResult<Loan>.Failure(
                "Loan.InvalidOwner",
                "El hogar, el artículo, el lote y el contacto son obligatorios.");
        }

        if (quantity <= 0)
        {
            return DomainResult<Loan>.Failure("Loan.InvalidQuantity", "La cantidad prestada debe ser mayor que cero.");
        }

        if (expected_return_date < DateOnly.FromDateTime(loaned_at_utc.UtcDateTime))
        {
            return DomainResult<Loan>.Failure(
                "Loan.InvalidExpectedReturnDate",
                "La fecha prevista de devolución no puede ser anterior a la del préstamo.");
        }

        return DomainResult<Loan>.Success(new Loan(
            household_id,
            item_id,
            lot_id,
            contact_id,
            quantity,
            expected_return_date,
            loaned_at_utc,
            notes));
    }

    /// <summary>Estado real del préstamo para la fecha indicada.</summary>
    public LoanStatus EffectiveStatus(DateOnly today)
    {
        if (Status == LoanStatus.Returned)
        {
            return LoanStatus.Returned;
        }

        return ExpectedReturnDate < today ? LoanStatus.Overdue : Status;
    }

    public bool IsOverdue(DateOnly today) => EffectiveStatus(today) == LoanStatus.Overdue;

    public DomainResult<Loan> Return(DateTimeOffset returned_at_utc)
    {
        if (Status == LoanStatus.Returned)
        {
            return DomainResult<Loan>.Failure("Loan.AlreadyReturned", "El préstamo ya fue devuelto.");
        }

        Status = LoanStatus.Returned;
        ReturnedAtUtc = returned_at_utc;
        MarkUpdated(returned_at_utc);
        return DomainResult<Loan>.Success(this);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
