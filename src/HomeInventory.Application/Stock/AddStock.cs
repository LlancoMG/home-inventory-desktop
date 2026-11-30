using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Stock;

public sealed record AddStockCommand(
    Guid ItemId,
    Guid SpaceId,
    decimal Quantity,
    DateOnly? ExpiryDate = null,
    string? Notes = null);

public sealed class AddStockHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public AddStockHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<Guid>> HandleAsync(
        AddStockCommand command,
        CancellationToken cancellation_token = default)
    {
        if (command.Quantity <= 0)
        {
            return Result<Guid>.Failure(new Error("Stock.InvalidQuantity", "La cantidad debe ser mayor que cero.", ErrorType.Validation));
        }

        var item = await _db_context.Items
            .FirstOrDefaultAsync(i => i.Id == command.ItemId, cancellation_token);

        if (item is null)
        {
            return Result<Guid>.Failure(StockErrors.ItemNotFound);
        }

        var space = await _db_context.Spaces
            .FirstOrDefaultAsync(s => s.Id == command.SpaceId, cancellation_token);

        if (space is null)
        {
            return Result<Guid>.Failure(StockErrors.SpaceNotFound);
        }

        var existing_lot = await _db_context.StockLots
            .FirstOrDefaultAsync(l => l.ItemId == command.ItemId && l.SpaceId == command.SpaceId && l.ExpiryDate == command.ExpiryDate && l.Status == StockLotStatus.Active, cancellation_token);

        if (existing_lot is not null)
        {
            var adjust_result = existing_lot.Adjust(command.Quantity, _clock.UtcNow);
            if (!adjust_result.IsSuccess)
            {
                return Result<Guid>.Failure(new Error(adjust_result.Error!.Code, adjust_result.Error.Message, ErrorType.Validation));
            }

            var movement_result = StockMovement.Create(
                _current_user.HouseholdId,
                command.ItemId,
                existing_lot.Id,
                StockMovementType.In,
                command.Quantity,
                null,
                command.SpaceId,
                null,
                _clock.UtcNow,
                _current_user.UserId,
                null);

            if (!movement_result.IsSuccess)
            {
                return Result<Guid>.Failure(new Error(movement_result.Error!.Code, movement_result.Error.Message, ErrorType.Validation));
            }

            await _db_context.StockMovements.AddAsync(movement_result.Value!, cancellation_token);
            await ChangedByOtherNotifications.NotifyItemChangedAsync(
                _db_context,
                _current_user,
                _clock,
                command.ItemId,
                ItemChangeAction.StockAdded,
                cancellation_token);
            await _db_context.SaveChangesAsync(cancellation_token);
            return Result<Guid>.Success(existing_lot.Id);
        }

        var lot_result = StockLot.Create(
            _current_user.HouseholdId,
            command.ItemId,
            command.SpaceId,
            command.Quantity,
            command.ExpiryDate,
            _clock.UtcNow,
            command.Notes);

        if (!lot_result.IsSuccess)
        {
            return Result<Guid>.Failure(new Error(lot_result.Error!.Code, lot_result.Error.Message, ErrorType.Validation));
        }

        var lot = lot_result.Value!;
        await _db_context.StockLots.AddAsync(lot, cancellation_token);

        var new_movement_result = StockMovement.Create(
            _current_user.HouseholdId,
            command.ItemId,
            lot.Id,
            StockMovementType.In,
            command.Quantity,
            null,
            command.SpaceId,
            null,
            _clock.UtcNow,
            _current_user.UserId,
            null);

        if (!new_movement_result.IsSuccess)
        {
            return Result<Guid>.Failure(new Error(new_movement_result.Error!.Code, new_movement_result.Error.Message, ErrorType.Validation));
        }

        await _db_context.StockMovements.AddAsync(new_movement_result.Value!, cancellation_token);
        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context,
            _current_user,
            _clock,
            command.ItemId,
            ItemChangeAction.StockAdded,
            cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result<Guid>.Success(lot.Id);
    }
}
