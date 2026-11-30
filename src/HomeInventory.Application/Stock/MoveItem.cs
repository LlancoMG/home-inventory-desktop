using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Stock;

public sealed record MoveItemCommand(
    Guid ItemId,
    Guid DestinationSpaceId);

public sealed class MoveItemHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public MoveItemHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        MoveItemCommand command,
        CancellationToken cancellation_token = default)
    {
        var lots = await _db_context.StockLots
            .Where(l => l.ItemId == command.ItemId && l.Status == StockLotStatus.Active && l.Quantity > 0)
            .ToListAsync(cancellation_token);

        if (lots.Count == 0)
        {
            return Result.Failure(StockErrors.ItemNotFound);
        }

        var destination_space = await _db_context.Spaces
            .FirstOrDefaultAsync(s => s.Id == command.DestinationSpaceId, cancellation_token);

        if (destination_space is null)
        {
            return Result.Failure(StockErrors.SpaceNotFound);
        }

        var moved = false;
        foreach (var lot in lots)
        {
            if (lot.SpaceId == command.DestinationSpaceId)
            {
                continue;
            }

            moved = true;
            var original_quantity = lot.Quantity;
            var transfer_result = lot.TransferPartiallyTo(command.DestinationSpaceId, original_quantity, _clock.UtcNow);
            if (!transfer_result.IsSuccess)
            {
                return Result.Failure(new Error(transfer_result.Error!.Code, transfer_result.Error.Message, ErrorType.Validation));
            }

            var destination_lot = transfer_result.Value!.DestinationLot;
            await _db_context.StockLots.AddAsync(destination_lot, cancellation_token);

            var movement_result = StockMovement.Create(
                _current_user.HouseholdId,
                lot.ItemId,
                lot.Id,
                StockMovementType.Transfer,
                original_quantity,
                lot.SpaceId,
                command.DestinationSpaceId,
                null,
                _clock.UtcNow,
                _current_user.UserId,
                null);

            if (!movement_result.IsSuccess)
            {
                return Result.Failure(new Error(movement_result.Error!.Code, movement_result.Error.Message, ErrorType.Validation));
            }

            await _db_context.StockMovements.AddAsync(movement_result.Value!, cancellation_token);
        }

        if (moved)
        {
            await ChangedByOtherNotifications.NotifyItemChangedAsync(
                _db_context,
                _current_user,
                _clock,
                command.ItemId,
                ItemChangeAction.Moved,
                cancellation_token);
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }
}
