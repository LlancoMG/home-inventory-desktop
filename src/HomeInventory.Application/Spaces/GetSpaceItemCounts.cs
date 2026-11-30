using HomeInventory.Application.Common;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

/// <summary>
/// Cantidad de artículos distintos con stock activo en un espacio. Se usa para
/// los marcadores de la vista 3D; no forma parte del contrato de la API.
/// </summary>
public sealed record SpaceItemCountDto(Guid SpaceId, int ItemCount);

/// <summary>
/// Cuenta artículos por espacio. Si <see cref="SpaceIds"/> es null se cuentan
/// todos los espacios; una lista vacía devuelve una lista vacía.
/// </summary>
public sealed record GetSpaceItemCountsQuery(IReadOnlyCollection<Guid>? SpaceIds = null);

public sealed class GetSpaceItemCountsHandler
{
    private readonly IAppDbContext _db_context;

    public GetSpaceItemCountsHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<IReadOnlyList<SpaceItemCountDto>>> HandleAsync(
        GetSpaceItemCountsQuery query,
        CancellationToken cancellation_token = default)
    {
        // Un lote agotado se conserva como historial, pero ya no representa un
        // artículo presente en el espacio.
        var lots = _db_context.StockLots
            .AsNoTracking()
            .Where(l => l.Status == StockLotStatus.Active && l.Quantity > 0);

        if (query.SpaceIds is { } space_ids)
        {
            if (space_ids.Count == 0)
            {
                return Result<IReadOnlyList<SpaceItemCountDto>>.Success([]);
            }

            lots = lots.Where(l => space_ids.Contains(l.SpaceId));
        }

        var rows = await lots
            .Select(l => new { l.SpaceId, l.ItemId })
            .ToListAsync(cancellation_token);

        var counts = rows
            .GroupBy(row => row.SpaceId)
            .Select(group => new SpaceItemCountDto(
                group.Key,
                group.Select(row => row.ItemId).Distinct().Count()))
            .ToList();

        return Result<IReadOnlyList<SpaceItemCountDto>>.Success(counts);
    }
}
