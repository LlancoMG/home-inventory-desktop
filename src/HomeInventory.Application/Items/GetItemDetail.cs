using HomeInventory.Application.Common;
using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Items;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Items;

public sealed record GetItemDetailQuery(Guid ItemId);

public sealed class GetItemDetailHandler
{
    private readonly IAppDbContext _db_context;

    public GetItemDetailHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<ItemDetailDto>> HandleAsync(
        GetItemDetailQuery query,
        CancellationToken cancellation_token = default)
    {
        var item = await _db_context.Items
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == query.ItemId, cancellation_token);

        if (item is null)
        {
            return Result<ItemDetailDto>.Failure(ItemErrors.NotFound);
        }

        var category = await _db_context.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == item.CategoryId, cancellation_token);

        var lots = await _db_context.StockLots
            .AsNoTracking()
            .Where(l => l.ItemId == query.ItemId)
            .ToListAsync(cancellation_token);

        var space_ids = lots.Select(l => l.SpaceId).Distinct().ToList();
        var spaces = await _db_context.Spaces
            .AsNoTracking()
            .Where(s => space_ids.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellation_token);

        var item_dto = new ItemDto(
            item.Id,
            item.CategoryId,
            category?.Name ?? string.Empty,
            item.Name,
            item.Description,
            item.Barcode,
            item.Brand,
            item.Unit,
            item.MinimumStock,
            item.ExpiryAlertDaysOverride,
            item.PurchasePrice,
            item.PurchaseDate,
            item.WarrantyUntil,
            item.SerialNumber,
            item.Tags,
            item.Notes,
            item.ExtraData,
            item.Version);

        var lot_dtos = lots
            .Select(l => new ItemStockLotDto(
                l.Id,
                l.SpaceId,
                spaces.TryGetValue(l.SpaceId, out var space) ? space.Name : string.Empty,
                l.Quantity,
                l.ExpiryDate,
                l.Status.ToString()))
            .OrderBy(l => l.SpaceName)
            .ToList();

        var primary_attachment_id = await _db_context.Attachments
            .AsNoTracking()
            .Where(a => a.OwnerType == AttachmentOwnerType.Item && a.OwnerId == query.ItemId)
            .OrderByDescending(a => a.IsPrimary)
            .Select(a => (Guid?)a.Id)
            .FirstOrDefaultAsync(cancellation_token);

        return Result<ItemDetailDto>.Success(
            new ItemDetailDto(item_dto, lot_dtos, primary_attachment_id));
    }
}
