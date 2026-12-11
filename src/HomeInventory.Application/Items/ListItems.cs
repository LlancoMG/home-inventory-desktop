using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Items;

/// <summary>Lista todos los artículos del hogar con su estado de stock y vencimiento.</summary>
public sealed record ListItemsQuery;

/// <summary>
/// Fila del listado de artículos. <c>IsLowStock</c> solo se marca cuando hay
/// stock y no supera el mínimo; sin unidades el artículo cuenta como
/// <c>IsOutOfStock</c>. <c>IsExpiringSoon</c> incluye los lotes ya vencidos.
/// </summary>
public sealed record ItemListRowDto(
    Guid ItemId,
    string Name,
    Guid CategoryId,
    string CategoryName,
    string LocationPath,
    decimal TotalQuantity,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    DateOnly? NearestExpiry,
    bool IsLowStock,
    bool IsOutOfStock,
    bool IsExpiringSoon);

public sealed class ListItemsHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public ListItemsHandler(IAppDbContext db_context, IClock? clock = null)
    {
        _db_context = db_context;
        _clock = clock ?? new SystemClock();
    }

    public async Task<Result<IReadOnlyList<ItemListRowDto>>> HandleAsync(
        ListItemsQuery query,
        CancellationToken cancellation_token = default)
    {
        var items = await _db_context.Items
            .AsNoTracking()
            .ToListAsync(cancellation_token);

        var categories = await _db_context.Categories
            .AsNoTracking()
            .ToDictionaryAsync(category => category.Id, cancellation_token);

        var lots_by_item = (await _db_context.StockLots
                .AsNoTracking()
                .Where(lot => lot.Status == StockLotStatus.Active)
                .ToListAsync(cancellation_token))
            .ToLookup(lot => lot.ItemId);

        var spaces = await _db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);

        var settings = await _db_context.AlertSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellation_token);
        var household_alert_days = settings?.ExpiryAlertDays ?? AlertSettings.default_expiry_alert_days;

        var today = DateOnly.FromDateTime(_clock.UtcNow.DateTime);
        var path_cache = new Dictionary<Guid, string>();
        var rows = new List<ItemListRowDto>(items.Count);

        foreach (var item in items)
        {
            var item_lots = lots_by_item[item.Id].ToList();
            var total_quantity = item_lots.Sum(lot => lot.Quantity);
            categories.TryGetValue(item.CategoryId, out var category);

            var alert_days = item.ExpiryAlertDaysOverride
                ?? category?.ExpiryAlertDays
                ?? household_alert_days;
            var nearest_expiry = item_lots
                .Where(lot => lot.Quantity > 0 && lot.ExpiryDate.HasValue)
                .Select(lot => lot.ExpiryDate)
                .Min();

            var location_path = string.Join(
                "; ",
                item_lots.Select(lot => lot.SpaceId)
                    .Distinct()
                    .Select(space_id => BuildPath(space_id, spaces, path_cache))
                    .Where(path => path.Length > 0));

            rows.Add(new ItemListRowDto(
                item.Id,
                item.Name,
                item.CategoryId,
                category?.Name ?? string.Empty,
                location_path,
                total_quantity,
                item.Unit,
                item.MinimumStock,
                nearest_expiry,
                IsLowStock: total_quantity > 0 && item.MinimumStock > 0 && total_quantity <= item.MinimumStock,
                IsOutOfStock: total_quantity <= 0,
                IsExpiringSoon: nearest_expiry is { } expiry && expiry <= today.AddDays(alert_days)));
        }

        return Result<IReadOnlyList<ItemListRowDto>>.Success(rows
            .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList());
    }

    private static string BuildPath(
        Guid space_id,
        IReadOnlyDictionary<Guid, Space> spaces,
        Dictionary<Guid, string> path_cache)
    {
        if (path_cache.TryGetValue(space_id, out var cached))
        {
            return cached;
        }

        var parts = new List<string>();
        var visited = new HashSet<Guid>();
        var current = spaces.TryGetValue(space_id, out var start) ? start : null;
        while (current is not null && visited.Add(current.Id))
        {
            parts.Add(current.Name);
            current = current.ParentId is Guid parent_id && spaces.TryGetValue(parent_id, out var parent) ? parent : null;
        }

        parts.Reverse();
        var path = string.Join(" › ", parts);
        path_cache[space_id] = path;
        return path;
    }
}
