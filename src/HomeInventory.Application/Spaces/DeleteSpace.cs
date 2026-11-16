using HomeInventory.Application.Common;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record DeleteSpaceCommand(
    Guid SpaceId,
    bool Cascade = false,
    long? ExpectedVersion = null);

public sealed class DeleteSpaceHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public DeleteSpaceHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(DeleteSpaceCommand command, CancellationToken cancellation_token = default)
    {
        var space = await _db_context.Spaces
            .FirstOrDefaultAsync(s => s.Id == command.SpaceId, cancellation_token);

        if (space is null)
        {
            return Result.Failure(SpaceErrors.NotFound);
        }

        if (command.ExpectedVersion is long expected_version &&
            expected_version != space.Version)
        {
            return Result.Failure(ConcurrencyErrors.VersionMismatch);
        }

        var all_spaces = await _db_context.Spaces
            .ToListAsync(cancellation_token);

        var lookup = all_spaces.ToLookup(s => s.ParentId);
        var descendant_spaces = new List<Space>();

        void CollectDescendants(Guid current_id)
        {
            foreach (var child in lookup[current_id])
            {
                descendant_spaces.Add(child);
                CollectDescendants(child.Id);
            }
        }

        CollectDescendants(space.Id);

        var target_space_ids = descendant_spaces
            .Select(s => s.Id)
            .Append(space.Id)
            .ToHashSet();

        var has_subspaces = descendant_spaces.Count > 0;
        var has_lots = await _db_context.StockLots
            .AnyAsync(l => target_space_ids.Contains(l.SpaceId) && l.Status == StockLotStatus.Active && l.Quantity > 0, cancellation_token);

        if ((has_subspaces || has_lots) && !command.Cascade)
        {
            return Result.Failure(SpaceErrors.HasContent);
        }

        var now = _clock.UtcNow;

        if (command.Cascade)
        {
            var lots_to_delete = await _db_context.StockLots
                .Where(l => target_space_ids.Contains(l.SpaceId))
                .ToListAsync(cancellation_token);

            foreach (var lot in lots_to_delete)
            {
                lot.Delete(now);
            }

            foreach (var descendant in descendant_spaces)
            {
                descendant.Delete(now);
            }
        }

        space.Delete(now);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result.Success();
    }
}
