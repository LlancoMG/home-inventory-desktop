using HomeInventory.Application.Common;

namespace HomeInventory.Application.Loans;

public static class LoanErrors
{
    public static readonly Error ContactNotFound = new(
        "Loan.ContactNotFound",
        "No se encontró el contacto.",
        ErrorType.NotFound);

    public static readonly Error LoanNotFound = new(
        "Loan.NotFound",
        "No se encontró el préstamo.",
        ErrorType.NotFound);

    public static readonly Error LotNotFound = new(
        "Loan.LotNotFound",
        "No se encontró el lote.",
        ErrorType.NotFound);

    public static readonly Error SpaceNotFound = new(
        "Loan.SpaceNotFound",
        "No se encontró el espacio.",
        ErrorType.NotFound);

    public static readonly Error InvalidQuantity = new(
        "Loan.InvalidQuantity",
        "La cantidad prestada debe ser mayor que cero y no superar el lote.",
        ErrorType.Validation);

    public static readonly Error InvalidExpectedReturnDate = new(
        "Loan.InvalidExpectedReturnDate",
        "La fecha prevista de devolución no puede ser anterior a la del préstamo.",
        ErrorType.Validation);

    public static readonly Error AlreadyReturned = new(
        "Loan.AlreadyReturned",
        "El préstamo ya fue devuelto.",
        ErrorType.Validation);

    public static readonly Error NotReturned = new(
        "Loan.NotReturned",
        "Solo se pueden borrar préstamos devueltos. Primero registra la devolución.",
        ErrorType.Validation);
}
