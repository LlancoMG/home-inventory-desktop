using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Items;

public sealed record DeleteItemCommand(
    Guid ItemId,
    long? ExpectedVersion = null);

public sealed class DeleteItemHandler
{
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

        var has_lots = await _db_context.StockLots
            .AnyAsync(l => l.ItemId == command.ItemId && l.Status == StockLotStatus.Active && l.Quantity > 0, cancellation_token);

        if (has_lots)
        {
            return Result.Failure(ItemErrors.HasContent);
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
