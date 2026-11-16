using HomeInventory.Application.Search;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Infrastructure.Persistence;

/// <summary>
/// Mantiene sincronizado el índice FTS5 cuando la API crea o actualiza un
/// artículo. Reutiliza la ruta jerárquica que ya usa la búsqueda del escritorio.
/// </summary>
public sealed class ItemSearchIndexer : IItemSearchIndexer
{
    private readonly AppDbContext _db_context;

    public ItemSearchIndexer(AppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task IndexItemAsync(
        Guid item_id,
        CancellationToken cancellation_token = default)
    {
        var item = await _db_context.Items
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == item_id, cancellation_token);

        if (item is null)
        {
            return;
        }

        var category_name = await _db_context.Categories
            .AsNoTracking()
            .Where(category => category.Id == item.CategoryId)
            .Select(category => category.Name)
            .FirstOrDefaultAsync(cancellation_token) ?? string.Empty;

        var location_path = await BuildLocationPathAsync(item_id, cancellation_token);
        await new Fts5SearchService(_db_context)
            .IndexItemAsync(_db_context, item, category_name, location_path, cancellation_token);
    }

    private async Task<string> BuildLocationPathAsync(
        Guid item_id,
        CancellationToken cancellation_token)
    {
        var lots = await _db_context.StockLots
            .AsNoTracking()
            .Where(lot => lot.ItemId == item_id && lot.Status == StockLotStatus.Active)
            .ToListAsync(cancellation_token);

        if (lots.Count == 0)
        {
            return string.Empty;
        }

        var spaces = await _db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);

        var paths = new List<string>();
        foreach (var space_id in lots.Select(lot => lot.SpaceId).Distinct())
        {
            if (!spaces.TryGetValue(space_id, out var current_space))
            {
                continue;
            }

            var parts = new List<string>();
            var visited_ids = new HashSet<Guid>();
            Space? space = current_space;
            while (space is not null && visited_ids.Add(space.Id))
            {
                parts.Add(space.Name);
                space = space.ParentId.HasValue && spaces.TryGetValue(space.ParentId.Value, out var parent)
                    ? parent
                    : null;
            }

            parts.Reverse();
            paths.Add(string.Join(" › ", parts));
        }

        return string.Join("; ", paths);
    }
}
