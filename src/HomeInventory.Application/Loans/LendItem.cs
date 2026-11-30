using HomeInventory.Application.Common;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Loans;

public sealed record LendItemCommand(
    Guid LotId,
    Guid ContactId,
    decimal Quantity,
    DateOnly ExpectedReturnDate,
    string? Notes = null);

/// <summary>
/// Presta una cantidad de un lote: descuenta el stock y deja el movimiento
/// `Loan` y el préstamo abierto (RN-11).
/// </summary>
public sealed class LendItemHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public LendItemHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<Guid>> HandleAsync(
        LendItemCommand command,
        CancellationToken cancellation_token = default)
    {
        if (command.Quantity <= 0)
        {
            return Result<Guid>.Failure(LoanErrors.InvalidQuantity);
        }

        var lot = await _db_context.StockLots
            .FirstOrDefaultAsync(l => l.Id == command.LotId, cancellation_token);

        if (lot is null)
        {
            return Result<Guid>.Failure(LoanErrors.LotNotFound);
        }

        var contact = await _db_context.Contacts
            .FirstOrDefaultAsync(c => c.Id == command.ContactId, cancellation_token);

        if (contact is null)
        {
            return Result<Guid>.Failure(LoanErrors.ContactNotFound);
        }

        if (lot.Quantity < command.Quantity)
        {
            return Result<Guid>.Failure(LoanErrors.InvalidQuantity);
        }

        var loan_result = Loan.Create(
            _current_user.HouseholdId,
            lot.ItemId,
            lot.Id,
            contact.Id,
            command.Quantity,
            command.ExpectedReturnDate,
            _clock.UtcNow,
            command.Notes);

        if (!loan_result.IsSuccess)
        {
            return Result<Guid>.Failure(new Error(
                loan_result.Error!.Code,
                loan_result.Error.Message,
                ErrorType.Validation));
        }

        var movement_result = StockMovement.Create(
            _current_user.HouseholdId,
            lot.ItemId,
            lot.Id,
            StockMovementType.Loan,
            command.Quantity,
            lot.SpaceId,
            null,
            $"Préstamo a {contact.Name}",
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

        var adjust_result = lot.Adjust(-command.Quantity, _clock.UtcNow);
        if (!adjust_result.IsSuccess)
        {
            return Result<Guid>.Failure(new Error(
                adjust_result.Error!.Code,
                adjust_result.Error.Message,
                ErrorType.Validation));
        }

        var loan = loan_result.Value!;
        await _db_context.Loans.AddAsync(loan, cancellation_token);
        await _db_context.StockMovements.AddAsync(movement_result.Value!, cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result<Guid>.Success(loan.Id);
    }
}
