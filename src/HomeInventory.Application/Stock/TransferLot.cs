using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Stock;

public sealed record TransferLotCommand(
    Guid LotId,
    Guid DestinationSpaceId,
    decimal Quantity);

public sealed class TransferLotHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public TransferLotHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        TransferLotCommand command,
        CancellationToken cancellation_token = default)
    {
        if (command.Quantity <= 0)
        {
            return Result.Failure(StockErrors.InvalidTransfer);
        }

        var source_lot = await _db_context.StockLots
            .FirstOrDefaultAsync(l => l.Id == command.LotId, cancellation_token);

        if (source_lot is null)
        {
            return Result.Failure(StockErrors.LotNotFound);
        }

        if (command.DestinationSpaceId == source_lot.SpaceId)
        {
            return Result.Failure(StockErrors.InvalidDestination);
        }

        var destination_space = await _db_context.Spaces
            .FirstOrDefaultAsync(s => s.Id == command.DestinationSpaceId, cancellation_token);

        if (destination_space is null)
        {
            return Result.Failure(StockErrors.SpaceNotFound);
        }

        var transfer_result = source_lot.TransferPartiallyTo(command.DestinationSpaceId, command.Quantity, _clock.UtcNow);
        if (!transfer_result.IsSuccess)
        {
            return Result.Failure(new Error(transfer_result.Error!.Code, transfer_result.Error.Message, ErrorType.Validation));
        }

        var destination_lot = transfer_result.Value!.DestinationLot;
        await _db_context.StockLots.AddAsync(destination_lot, cancellation_token);

        var movement_result = StockMovement.Create(
            _current_user.HouseholdId,
            source_lot.ItemId,
            source_lot.Id,
            StockMovementType.Transfer,
            command.Quantity,
            source_lot.SpaceId,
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
        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context,
            _current_user,
            _clock,
            source_lot.ItemId,
            ItemChangeAction.StockTransferred,
            cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result.Success();
    }
}
