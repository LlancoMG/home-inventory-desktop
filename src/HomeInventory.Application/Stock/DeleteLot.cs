using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Stock;

public sealed record DeleteLotCommand(
    Guid LotId,
    string? Reason = null);

/// <summary>
/// Elimina un lote completo: registra la salida de lo que quedaba, lo deja
/// agotado y lo borra de forma lógica para que no vuelva a aparecer.
/// </summary>
public sealed class DeleteLotHandler
{
    private const string default_reason = "Lote eliminado";

    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public DeleteLotHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        DeleteLotCommand command,
        CancellationToken cancellation_token = default)
    {
        var lot = await _db_context.StockLots
            .FirstOrDefaultAsync(l => l.Id == command.LotId, cancellation_token);

        if (lot is null)
        {
            return Result.Failure(StockErrors.LotNotFound);
        }

        var removal_result = await StockLotRemoval.RemoveAsync(
            _db_context,
            _current_user,
            _clock,
            lot,
            string.IsNullOrWhiteSpace(command.Reason) ? default_reason : command.Reason,
            cancellation_token);

        if (removal_result.IsFailure)
        {
            return removal_result;
        }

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

/// <summary>
/// Lógica compartida para vaciar y borrar un lote. No guarda cambios: quien la
/// llama decide cuándo confirmar, para poder borrar varios lotes juntos.
/// </summary>
internal static class StockLotRemoval
{
    public static async Task<Result> RemoveAsync(
        IAppDbContext db_context,
        ICurrentUser current_user,
        IClock clock,
        StockLot lot,
        string reason,
        CancellationToken cancellation_token)
    {
        var remaining_quantity = lot.Quantity;
        if (remaining_quantity > 0)
        {
            // La salida queda en el historial aunque el lote desaparezca.
            var movement_result = StockMovement.Create(
                current_user.HouseholdId,
                lot.ItemId,
                lot.Id,
                StockMovementType.Out,
                remaining_quantity,
                lot.SpaceId,
                null,
                reason,
                clock.UtcNow,
                current_user.UserId,
                null);

            if (!movement_result.IsSuccess)
            {
                return Result.Failure(new Error(movement_result.Error!.Code, movement_result.Error.Message, ErrorType.Validation));
            }

            lot.Adjust(-remaining_quantity, clock.UtcNow);
            await db_context.StockMovements.AddAsync(movement_result.Value!, cancellation_token);
        }

        lot.Delete(clock.UtcNow);
        return Result.Success();
    }
}
