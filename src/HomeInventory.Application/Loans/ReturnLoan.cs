using HomeInventory.Application.Common;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Loans;

public sealed record ReturnLoanCommand(Guid LoanId, Guid DestinationSpaceId);

/// <summary>
/// Devuelve un préstamo completo: repone la cantidad en el espacio elegido y
/// deja el movimiento `LoanReturn` (RN-11).
/// </summary>
public sealed class ReturnLoanHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public ReturnLoanHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<Guid>> HandleAsync(
        ReturnLoanCommand command,
        CancellationToken cancellation_token = default)
    {
        var loan = await _db_context.Loans
            .FirstOrDefaultAsync(l => l.Id == command.LoanId, cancellation_token);

        if (loan is null)
        {
            return Result<Guid>.Failure(LoanErrors.LoanNotFound);
        }

        if (loan.Status == LoanStatus.Returned)
        {
            return Result<Guid>.Failure(LoanErrors.AlreadyReturned);
        }

        var destination_space = await _db_context.Spaces
            .FirstOrDefaultAsync(s => s.Id == command.DestinationSpaceId, cancellation_token);

        if (destination_space is null)
        {
            return Result<Guid>.Failure(LoanErrors.SpaceNotFound);
        }

        var source_lot = await _db_context.StockLots
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == loan.LotId, cancellation_token);
        var expiry_date = source_lot?.ExpiryDate;

        var existing_lot = await _db_context.StockLots
            .FirstOrDefaultAsync(
                l => l.ItemId == loan.ItemId &&
                    l.SpaceId == command.DestinationSpaceId &&
                    l.ExpiryDate == expiry_date &&
                    l.Status == StockLotStatus.Active,
                cancellation_token);

        // Las cantidades y los identificadores ya están validados: el lote de
        // devolución siempre se puede crear y la devolución no puede fallar.
        var returned_lot = existing_lot ?? StockLot.Create(
            _current_user.HouseholdId,
            loan.ItemId,
            command.DestinationSpaceId,
            loan.Quantity,
            expiry_date,
            _clock.UtcNow).Value!;

        var movement_result = StockMovement.Create(
            _current_user.HouseholdId,
            loan.ItemId,
            returned_lot.Id,
            StockMovementType.LoanReturn,
            loan.Quantity,
            null,
            command.DestinationSpaceId,
            "Devolución de préstamo",
            _clock.UtcNow,
            _current_user.UserId,
            null);

        if (!movement_result.IsSuccess)
        {
            return Result<Guid>.Failure(new Error(
                movement_result.Error!.Code,
                movement_result.Error.Message,
                ErrorType.Validation));
        }

        loan.Return(_clock.UtcNow);

        if (existing_lot is null)
        {
            await _db_context.StockLots.AddAsync(returned_lot, cancellation_token);
        }
        else
        {
            existing_lot.Adjust(loan.Quantity, _clock.UtcNow);
        }

        await _db_context.StockMovements.AddAsync(movement_result.Value!, cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result<Guid>.Success(returned_lot.Id);
    }
}
