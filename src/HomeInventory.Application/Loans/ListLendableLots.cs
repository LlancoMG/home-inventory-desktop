using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Loans;

public sealed record ListLendableLotsQuery;

public sealed record LendableLotDto(
    Guid LotId,
    Guid ItemId,
    string ItemName,
    UnitOfMeasure Unit,
    Guid SpaceId,
    string LocationPath,
    decimal Quantity,
    DateOnly? ExpiryDate);

/// <summary>
/// Lista los lotes con stock disponible para ofrecerlos en el alta de un
/// préstamo. Incluye la ruta de ubicación para distinguir lotes del mismo
/// artículo guardados en espacios diferentes.
/// </summary>
public sealed class ListLendableLotsHandler
{
    private readonly IAppDbContext _db_context;

    public ListLendableLotsHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<IReadOnlyList<LendableLotDto>>> HandleAsync(
        ListLendableLotsQuery query,
        CancellationToken cancellation_token = default)
    {
        var lots = await _db_context.StockLots
            .AsNoTracking()
            .Where(lot => lot.Status == StockLotStatus.Active && lot.Quantity > 0)
            .ToListAsync(cancellation_token);

        if (lots.Count == 0)
        {
            return Result<IReadOnlyList<LendableLotDto>>.Success([]);
        }

        var item_ids = lots.Select(lot => lot.ItemId).Distinct().ToList();
        var items = await _db_context.Items
            .AsNoTracking()
            .Where(item => item_ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellation_token);

        var spaces = await _db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);

        var result = lots
            .Where(lot => items.ContainsKey(lot.ItemId))
            .Select(lot =>
            {
                var item = items[lot.ItemId];
                return new LendableLotDto(
                    lot.Id,
                    lot.ItemId,
                    item.Name,
                    item.Unit,
                    lot.SpaceId,
                    BuildLocationPath(spaces, lot.SpaceId),
                    lot.Quantity,
                    lot.ExpiryDate);
            })
            .OrderBy(lot => lot.ItemName)
            .ThenBy(lot => lot.ExpiryDate ?? DateOnly.MaxValue)
            .ThenBy(lot => lot.LocationPath)
            .ToList();

        return Result<IReadOnlyList<LendableLotDto>>.Success(result);
    }

    private static string BuildLocationPath(
        IReadOnlyDictionary<Guid, Space> spaces,
        Guid space_id)
    {
        var parts = new List<string>();
        var visited_ids = new HashSet<Guid>();
        var current_id = space_id;

        while (visited_ids.Add(current_id) &&
            spaces.TryGetValue(current_id, out var space))
        {
            parts.Add(space.Name);

            if (space.ParentId is not Guid parent_id)
            {
                break;
            }

            current_id = parent_id;
        }

        parts.Reverse();
        return string.Join(" › ", parts);
    }
}
