using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Search;

public sealed record SearchItemsQuery(
    string SearchText,
    Guid? CategoryId = null,
    Guid? SpaceId = null,
    ItemStatusFilter? StatusFilter = null,
    int Limit = 50);

public enum ItemStatusFilter
{
    All,
    LowStock,
    OutOfStock,
    ExpiringSoon
}

public sealed class SearchItemsHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ISearchService _search_service;
    private readonly IClock _clock;

    public SearchItemsHandler(
        IAppDbContext db_context,
        ISearchService search_service,
        IClock? clock = null)
    {
        _db_context = db_context;
        _search_service = search_service;
        _clock = clock ?? new SystemClock();
    }

    public async Task<Result<SearchResultsDto>> HandleAsync(
        SearchItemsQuery query,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(query.SearchText))
        {
            return Result<SearchResultsDto>.Failure(SearchErrors.EmptySearchText);
        }

        var search_text = query.SearchText.Trim();
        var fts_results = await _search_service.SearchAsync(search_text, query.Limit, cancellation_token);

        // El índice FTS5 no contiene el código de barras: se busca aparte por
        // coincidencia exacta para que el escaneo encuentre el artículo aunque
        // el código no se haya indexado y tenga solo dígitos.
        var barcode_item_ids = await _db_context.Items
            .AsNoTracking()
            .Where(i => i.Barcode == search_text)
            .Select(i => i.Id)
            .ToListAsync(cancellation_token);

        var item_ids = barcode_item_ids
            .Concat(fts_results.Select(r => r.ItemId))
            .Distinct()
            .Take(query.Limit)
            .ToList();

        if (item_ids.Count == 0)
        {
            return Result<SearchResultsDto>.Success(new SearchResultsDto([], 0));
        }

        var items = await _db_context.Items
            .AsNoTracking()
            .Where(i => item_ids.Contains(i.Id))
            .ToListAsync(cancellation_token);

        var categories = await _db_context.Categories
            .AsNoTracking()
            .Where(c => items.Select(i => i.CategoryId).Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellation_token);

        var lots = await _db_context.StockLots
            .AsNoTracking()
            .Where(l => item_ids.Contains(l.ItemId) && l.Status == StockLotStatus.Active)
            .ToListAsync(cancellation_token);

        var spaces = await _db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(s => s.Id, cancellation_token);

        var settings = await _db_context.AlertSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellation_token);
        var household_alert_days =
            settings?.ExpiryAlertDays ?? AlertSettings.default_expiry_alert_days;

        var item_order = item_ids
            .Select((id, index) => (id, index))
            .ToDictionary(x => x.id, x => x.index);

        var ordered_items = items
            .OrderBy(i => item_order.TryGetValue(i.Id, out var idx) ? idx : int.MaxValue);

        var today = DateOnly.FromDateTime(_clock.UtcNow.DateTime);
        var results = new List<SearchResultDto>();

        foreach (var item in ordered_items)
        {
            if (query.CategoryId is Guid category_id && item.CategoryId != category_id)
            {
                continue;
            }

            var item_lots = lots.Where(l => l.ItemId == item.Id).ToList();
            if (query.SpaceId is Guid space_id && !item_lots.Any(l => l.SpaceId == space_id))
            {
                continue;
            }

            var total_quantity = item_lots.Sum(l => l.Quantity);
            if (query.StatusFilter == ItemStatusFilter.OutOfStock && total_quantity > 0)
            {
                continue;
            }

            if (query.StatusFilter == ItemStatusFilter.LowStock && total_quantity > item.MinimumStock)
            {
                continue;
            }

            if (query.StatusFilter == ItemStatusFilter.ExpiringSoon)
            {
                var alert_days = item.ExpiryAlertDaysOverride
                    ?? (categories.TryGetValue(item.CategoryId, out var category) && category.ExpiryAlertDays.HasValue
                        ? category.ExpiryAlertDays.Value
                        : household_alert_days);

                var is_expiring = item_lots.Any(l => l.ExpiryDate.HasValue && l.ExpiryDate.Value <= today.AddDays(alert_days));
                if (!is_expiring)
                {
                    continue;
                }
            }

            var location_path = BuildLocationPath(item_lots, spaces);
            var category_name = categories.TryGetValue(item.CategoryId, out var cat) ? cat.Name : string.Empty;

            results.Add(new SearchResultDto(
                item.Id,
                item.Name,
                category_name,
                location_path,
                total_quantity,
                item.Unit));
        }

        return Result<SearchResultsDto>.Success(new SearchResultsDto(results, results.Count));
    }

    private static string BuildLocationPath(IEnumerable<StockLot> lots, IReadOnlyDictionary<Guid, Space> spaces)
    {
        var distinct_space_ids = lots.Select(l => l.SpaceId).Distinct();
        var paths = new List<string>();

        foreach (var space_id in distinct_space_ids)
        {
            if (spaces.TryGetValue(space_id, out var current))
            {
                var parts = new List<string>();
                var visited = new HashSet<Guid>();
                Space? s = current;
                while (s is not null && visited.Add(s.Id))
                {
                    parts.Add(s.Name);
                    s = s.ParentId.HasValue && spaces.TryGetValue(s.ParentId.Value, out var parent) ? parent : null;
                }
                parts.Reverse();
                paths.Add(string.Join(" › ", parts));
            }
        }

        return string.Join("; ", paths);
    }
}
