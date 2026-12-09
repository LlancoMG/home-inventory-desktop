using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Stock;

public sealed record SetItemStockCommand(
    Guid ItemId,
    decimal Quantity,
    UnitOfMeasure Unit);

/// <summary>
/// Fija la cantidad total de un artículo y, si hace falta, su unidad. Se usa
/// después de crear un artículo por texto para aplicar la cantidad indicada en
/// el chat. Conserva los lotes existentes y registra un ajuste por cada cambio.
/// </summary>
public sealed class SetItemStockHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public SetItemStockHandler(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock)
    {
        _db_context = db_context ?? throw new ArgumentNullException(nameof(db_context));
        _current_user = current_user ?? throw new ArgumentNullException(nameof(current_user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<Result> HandleAsync(
        SetItemStockCommand command,
        CancellationToken cancellation_token = default)
    {
        if (command.Quantity < 0m || command.Quantity > 1_000_000m)
        {
            return Result.Failure(new Error(
                "Stock.InvalidQuantity",
                "La cantidad debe estar entre 0 y 1.000.000.",
                ErrorType.Validation));
        }

        var item = await _db_context.Items
            .FirstOrDefaultAsync(
                candidate => candidate.Id == command.ItemId,
                cancellation_token);
        if (item is null)
        {
            return Result.Failure(StockErrors.ItemNotFound);
        }

        var unit_changed = item.Unit != command.Unit;
        if (unit_changed)
        {
            var update_result = item.Update(
                item.Name,
                item.Description,
                command.Unit,
                item.MinimumStock,
                item.Barcode,
                item.Brand,
                item.ExpiryAlertDaysOverride,
                item.PurchasePrice,
                item.PurchaseDate,
                item.WarrantyUntil,
                item.SerialNumber,
                item.Tags,
                item.Notes,
                item.ExtraData,
                _clock.UtcNow);
            if (!update_result.IsSuccess)
            {
                return Result.Failure(new Error(
                    update_result.Error!.Code,
                    update_result.Error.Message,
                    ErrorType.Validation));
            }
        }

        var lots = (await _db_context.StockLots
                .Where(lot => lot.ItemId == command.ItemId
                    && lot.Status == StockLotStatus.Active)
                .ToListAsync(cancellation_token))
            .OrderBy(lot => lot.ExpiryDate ?? DateOnly.MaxValue)
            .ThenBy(lot => lot.ReceivedAt)
            .ToList();

        var current_total = lots.Sum(lot => lot.Quantity);
        var difference = command.Quantity - current_total;
        if (difference == 0m)
        {
            if (unit_changed)
            {
                await _db_context.SaveChangesAsync(cancellation_token);
            }

            return Result.Success();
        }

        if (difference > 0m)
        {
            if (lots.Count == 0)
            {
                return Result.Failure(new Error(
                    "Stock.NoLot",
                    "El artículo no tiene un lote activo para ajustar.",
                    ErrorType.Validation));
            }

            var lot = lots[0];
            var adjust_result = lot.Adjust(difference, _clock.UtcNow);
            if (!adjust_result.IsSuccess)
            {
                return Result.Failure(new Error(
                    adjust_result.Error!.Code,
                    adjust_result.Error.Message,
                    ErrorType.Validation));
            }

            var movement_result = CreateMovement(
                lot,
                difference,
                is_increase: true);
            if (movement_result.IsFailure)
            {
                return movement_result;
            }
        }
        else
        {
            var remaining = -difference;
            foreach (var lot in lots)
            {
                if (remaining <= 0m)
                {
                    break;
                }

                var reduction = Math.Min(lot.Quantity, remaining);
                if (reduction <= 0m)
                {
                    continue;
                }

                var adjust_result = lot.Adjust(-reduction, _clock.UtcNow);
                if (!adjust_result.IsSuccess)
                {
                    return Result.Failure(new Error(
                        adjust_result.Error!.Code,
                        adjust_result.Error.Message,
                        ErrorType.Validation));
                }

                var movement_result = CreateMovement(
                    lot,
                    reduction,
                    is_increase: false);
                if (movement_result.IsFailure)
                {
                    return movement_result;
                }

                remaining -= reduction;
            }
        }

        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context,
            _current_user,
            _clock,
            item.Id,
            ItemChangeAction.StockAdjusted,
            cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }

    private Result CreateMovement(
        StockLot lot,
        decimal quantity,
        bool is_increase)
    {
        var movement_result = StockMovement.Create(
            _current_user.HouseholdId,
            lot.ItemId,
            lot.Id,
            StockMovementType.Adjustment,
            quantity,
            is_increase ? null : lot.SpaceId,
            is_increase ? lot.SpaceId : null,
            "Carga por asistente",
            _clock.UtcNow,
            _current_user.UserId,
            null);
        if (!movement_result.IsSuccess)
        {
            return Result.Failure(new Error(
                movement_result.Error!.Code,
                movement_result.Error.Message,
                ErrorType.Validation));
        }

        _db_context.StockMovements.Add(movement_result.Value!);
        return Result.Success();
    }
}
