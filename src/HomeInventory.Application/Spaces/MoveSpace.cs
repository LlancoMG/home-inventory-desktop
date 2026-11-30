using HomeInventory.Application.Common;
using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Spaces;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record MoveSpaceCommand(
    Guid SpaceId,
    Guid? NewParentId,
    long? ExpectedVersion = null,
    decimal? PositionX = null,
    decimal? PositionZ = null,
    bool PlaceAutomatically = false);

public sealed class MoveSpaceHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public MoveSpaceHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result<long>> HandleAsync(MoveSpaceCommand command, CancellationToken cancellation_token = default)
    {
        var space = await _db_context.Spaces
            .FirstOrDefaultAsync(s => s.Id == command.SpaceId, cancellation_token);

        if (space is null)
        {
            return Result<long>.Failure(SpaceErrors.NotFound);
        }

        if (command.ExpectedVersion is long expected_version &&
            expected_version != space.Version)
        {
            return Result<long>.Failure(ConcurrencyErrors.VersionMismatch);
        }

        if (command.NewParentId == space.Id)
        {
            return Result<long>.Failure(SpaceErrors.CannotContainItself);
        }

        var all_spaces = await _db_context.Spaces
            .AsNoTracking()
            .ToListAsync(cancellation_token);

        var lookup = all_spaces.ToLookup(s => s.ParentId);
        var descendants = new HashSet<Guid>();

        void CollectDescendants(Guid current_id)
        {
            foreach (var child in lookup[current_id])
            {
                if (descendants.Add(child.Id))
                {
                    CollectDescendants(child.Id);
                }
            }
        }

        CollectDescendants(space.Id);

        if (command.NewParentId is Guid target_parent_id && descendants.Contains(target_parent_id))
        {
            return Result<long>.Failure(SpaceErrors.CannotContainDescendant);
        }

        SpaceType? new_parent_type = null;
        Space? new_parent = null;
        if (command.NewParentId is Guid new_parent_id)
        {
            var parent = await _db_context.Spaces
                .FirstOrDefaultAsync(s => s.Id == new_parent_id, cancellation_token);

            if (parent is null)
            {
                return Result<long>.Failure(SpaceErrors.ParentNotFound);
            }

            if (!Space.CanContain(parent.Type, space.Type))
            {
                return Result<long>.Failure(SpaceErrors.InvalidParent);
            }

            new_parent = parent;
            new_parent_type = parent.Type;
        }
        else if (space.Type != SpaceType.Home)
        {
            return Result<long>.Failure(SpaceErrors.InvalidParent);
        }

        var parent_changed = command.NewParentId != space.ParentId;
        var move_result = space.MoveTo(command.NewParentId, new_parent_type, descendants, _clock.UtcNow);
        if (!move_result.IsSuccess)
        {
            return Result<long>.Failure(new Error(move_result.Error!.Code, move_result.Error.Message, ErrorType.Validation));
        }

        // Al cambiar de padre la posición anterior queda en el sistema del padre
        // viejo. Se coloca en el nuevo padre respetando el punto pedido o, si no
        // hay uno, buscando el primer hueco libre sin salir de sus límites.
        if (parent_changed || command.PlaceAutomatically || command.PositionX.HasValue || command.PositionZ.HasValue)
        {
            var siblings = all_spaces
                .Where(candidate => candidate.ParentId == command.NewParentId
                    && candidate.Id != space.Id
                    && !descendants.Contains(candidate.Id))
                .Select(candidate => new SpacePlacementRect(
                    candidate.PositionX,
                    candidate.PositionZ,
                    candidate.Width,
                    candidate.Depth));

            var (position_x, position_z) = SpacePlacementPlanner.FindPlacement(
                command.PlaceAutomatically ? null : command.PositionX,
                command.PlaceAutomatically ? null : command.PositionZ,
                space.Width,
                space.Depth,
                new_parent?.Width,
                new_parent?.Depth,
                siblings);

            var layout_result = space.UpdateLayout(
                new Position3D(position_x, space.PositionY, position_z),
                space.Dimensions,
                space.RotationYDegrees,
                space.Color,
                _clock.UtcNow);

            if (!layout_result.IsSuccess)
            {
                return Result<long>.Failure(new Error(
                    layout_result.Error!.Code,
                    layout_result.Error.Message,
                    ErrorType.Validation));
            }
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<long>.Success(space.Version);
    }
}
