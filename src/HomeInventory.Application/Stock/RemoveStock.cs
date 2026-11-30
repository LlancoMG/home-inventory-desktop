using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Stock;

public sealed record RemoveStockCommand(
    Guid LotId,
    decimal Quantity,
    string? Reason = null);

public sealed class RemoveStockHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public RemoveStockHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        RemoveStockCommand command,
        CancellationToken cancellation_token = default)
    {
        if (command.Quantity <= 0)
        {
            return Result.Failure(new Error("Stock.InvalidQuantity", "La cantidad debe ser mayor que cero.", ErrorType.Validation));
        }

        var lot = await _db_context.StockLots
            .FirstOrDefaultAsync(l => l.Id == command.LotId, cancellation_token);

        if (lot is null)
        {
            return Result.Failure(StockErrors.LotNotFound);
        }

        var adjust_result = lot.Adjust(-command.Quantity, _clock.UtcNow);
        if (!adjust_result.IsSuccess)
        {
            return Result.Failure(new Error(adjust_result.Error!.Code, adjust_result.Error.Message, ErrorType.Validation));
        }

        var movement_result = StockMovement.Create(
            _current_user.HouseholdId,
            lot.ItemId,
            lot.Id,
            StockMovementType.Out,
            command.Quantity,
            lot.SpaceId,
            null,
            command.Reason,
            _clock.UtcNow,
            _current_user.UserId,
            null);

        if (!movement_result.IsSuccess)
        {
            return Result.Failure(new Error(movement_result.Error!.Code, movement_result.Error.Message, ErrorType.Validation));
        }

        await _db_context.StockMovements.AddAsync(movement_result.Value!, cancellation_token);
        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context,
            _current_user,
            _clock,
            lot.ItemId,
            ItemChangeAction.StockRemoved,
            cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result.Success();
    }
}
