using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Stock;

public sealed record GetMovementHistoryQuery(Guid ItemId);

public sealed class GetMovementHistoryHandler
{
    private readonly IAppDbContext _db_context;

    public GetMovementHistoryHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<MovementHistoryDto>> HandleAsync(
        GetMovementHistoryQuery query,
        CancellationToken cancellation_token = default)
    {
        var item = await _db_context.Items
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == query.ItemId, cancellation_token);

        if (item is null)
        {
            return Result<MovementHistoryDto>.Failure(StockErrors.ItemNotFound);
        }

        var movements = (await _db_context.StockMovements
            .AsNoTracking()
            .Where(m => m.ItemId == query.ItemId)
            .Select(m => new StockMovementDto(
                m.Id,
                m.ItemId,
                m.LotId,
                m.Type,
                m.Quantity,
                m.FromSpaceId,
                m.ToSpaceId,
                m.Reason,
                m.OccurredAtUtc,
                m.UserId))
            .ToListAsync(cancellation_token))
            .OrderByDescending(m => m.OccurredAtUtc)
            .ToList();

        return Result<MovementHistoryDto>.Success(new MovementHistoryDto(query.ItemId, item.Name, movements));
    }
}
