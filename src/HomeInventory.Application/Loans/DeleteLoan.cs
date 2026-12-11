using HomeInventory.Application.Common;
using HomeInventory.Domain.Loans;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Loans;

public sealed record DeleteLoanCommand(Guid LoanId);

/// <summary>
/// Quita un préstamo ya devuelto de la lista (borrado lógico). Un préstamo
/// vigente no se puede borrar: primero hay que devolverlo para que el stock
/// vuelva a su lugar. Los movimientos de stock quedan en el historial.
/// </summary>
public sealed class DeleteLoanHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public DeleteLoanHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        DeleteLoanCommand command,
        CancellationToken cancellation_token = default)
    {
        var loan = await _db_context.Loans
            .FirstOrDefaultAsync(l => l.Id == command.LoanId, cancellation_token);

        if (loan is null)
        {
            return Result.Failure(LoanErrors.LoanNotFound);
        }

        if (loan.Status != LoanStatus.Returned)
        {
            return Result.Failure(LoanErrors.NotReturned);
        }

        loan.Delete(_clock.UtcNow);
        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }
}
