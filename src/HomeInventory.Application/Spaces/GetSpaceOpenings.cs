using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record GetSpaceOpeningsQuery(Guid SpaceId);

public sealed class GetSpaceOpeningsHandler
{
    private readonly IAppDbContext _db_context;

    public GetSpaceOpeningsHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<IReadOnlyList<SpaceWallDto>>> HandleAsync(
        GetSpaceOpeningsQuery query,
        CancellationToken cancellation_token = default)
    {
        var space_exists = await _db_context.Spaces
            .AnyAsync(space => space.Id == query.SpaceId, cancellation_token);

        if (!space_exists)
        {
            return Result<IReadOnlyList<SpaceWallDto>>.Failure(SpaceErrors.NotFound);
        }

        var walls = await _db_context.SpaceWalls
            .AsNoTracking()
            .Where(wall => wall.SpaceId == query.SpaceId)
            .ToListAsync(cancellation_token);

        var wall_ids = walls.Select(wall => wall.Id).ToHashSet();
        var doors = await _db_context.SpaceDoors
            .AsNoTracking()
            .Where(door => wall_ids.Contains(door.WallId))
            .ToListAsync(cancellation_token);

        return Result<IReadOnlyList<SpaceWallDto>>.Success(
            SpaceOpeningMapper.Map(walls, doors));
    }
}
