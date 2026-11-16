using HomeInventory.Application.Common;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record GetSpaceContentsQuery(Guid SpaceId);

public sealed class GetSpaceContentsHandler
{
    private readonly IAppDbContext _db_context;

    public GetSpaceContentsHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<SpaceContentsDto>> HandleAsync(
        GetSpaceContentsQuery query,
        CancellationToken cancellation_token = default)
    {
        var space = await _db_context.Spaces
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == query.SpaceId, cancellation_token);

        if (space is null)
        {
            return Result<SpaceContentsDto>.Failure(SpaceErrors.NotFound);
        }

        var child_spaces = await _db_context.Spaces
            .AsNoTracking()
            .Where(s => s.ParentId == query.SpaceId)
            .OrderBy(s => s.SortOrder)
            .ThenBy(s => s.Name)
            .Select(s => new SpaceDto(
                s.Id,
                s.ParentId,
                s.Type,
                s.Name,
                s.Description,
                s.PositionX,
                s.PositionY,
                s.PositionZ,
                s.Width,
                s.Height,
                s.Depth,
                s.RotationYDegrees,
                s.Color,
                s.SortOrder,
                s.Version,
                s.ShapeKind,
                s.ShapePoints))
            .ToListAsync(cancellation_token);

        // Los lotes agotados se conservan como historial, pero no deben seguir
        // apareciendo en el espacio del que se movió el artículo.
        var lots = await _db_context.StockLots
            .AsNoTracking()
            .Where(l => l.SpaceId == query.SpaceId
                && l.Status == StockLotStatus.Active
                && l.Quantity > 0)
            .ToListAsync(cancellation_token);

        var item_ids = lots.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db_context.Items
            .AsNoTracking()
            .Where(i => item_ids.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, cancellation_token);

        var lot_dtos = lots
            .Where(l => items.ContainsKey(l.ItemId))
            .Select(l => new SpaceStockLotDto(
                l.Id,
                l.ItemId,
                items[l.ItemId].Name,
                l.Quantity,
                items[l.ItemId].Unit.ToString(),
                l.ExpiryDate,
                l.Status.ToString()))
            .OrderBy(l => l.ItemName)
            .ToList();

        var space_dto = new SpaceDto(
            space.Id,
            space.ParentId,
            space.Type,
            space.Name,
            space.Description,
            space.PositionX,
            space.PositionY,
            space.PositionZ,
            space.Width,
            space.Height,
            space.Depth,
            space.RotationYDegrees,
            space.Color,
            space.SortOrder,
            space.Version,
            space.ShapeKind,
            space.ShapePoints);

        return Result<SpaceContentsDto>.Success(new SpaceContentsDto(space_dto, child_spaces, lot_dtos));
    }
}
