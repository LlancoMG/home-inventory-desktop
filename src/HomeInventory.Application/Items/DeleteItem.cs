using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Application.Stock;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Items;

/// <summary>
/// Con <c>DeleteActiveLots</c> se vacían y eliminan primero los lotes con
/// stock; sin él, un artículo con stock no se elimina.
/// </summary>
public sealed record DeleteItemCommand(
    Guid ItemId,
    long? ExpectedVersion = null,
    bool DeleteActiveLots = false);

public sealed class DeleteItemHandler
{
    private const string deleted_item_reason = "Artículo eliminado";

    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public DeleteItemHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        DeleteItemCommand command,
        CancellationToken cancellation_token = default)
    {
        var item = await _db_context.Items
            .FirstOrDefaultAsync(i => i.Id == command.ItemId, cancellation_token);

        if (item is null)
        {
            return Result.Failure(ItemErrors.NotFound);
        }

        if (command.ExpectedVersion is long expected_version &&
            expected_version != item.Version)
        {
            return Result.Failure(ConcurrencyErrors.VersionMismatch);
        }

        var active_lots = await _db_context.StockLots
            .Where(l => l.ItemId == command.ItemId && l.Status == StockLotStatus.Active && l.Quantity > 0)
            .ToListAsync(cancellation_token);

        if (active_lots.Count > 0 && !command.DeleteActiveLots)
        {
            return Result.Failure(ItemErrors.HasContent);
        }

        foreach (var lot in active_lots)
        {
            var removal_result = await StockLotRemoval.RemoveAsync(
                _db_context,
                _current_user,
                _clock,
                lot,
                deleted_item_reason,
                cancellation_token);

            if (removal_result.IsFailure)
            {
                return removal_result;
            }
        }

        item.Delete(_clock.UtcNow);
        await ChangedByOtherNotifications.NotifyItemChangedAsync(
            _db_context,
            _current_user,
            _clock,
            item.Id,
            ItemChangeAction.Deleted,
            cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }
}
