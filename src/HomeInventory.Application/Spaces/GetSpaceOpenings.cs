using HomeInventory.Application.Common;
using HomeInventory.Domain.Spaces;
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
        var space = await _db_context.Spaces
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == query.SpaceId, cancellation_token);
        if (space is null)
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

        if (walls.Count == 0 && !space.WallPerimeterInitialized)
        {
            var perimeter_walls = SpaceWallPerimeterBuilder.Build(space)
                .Select(wall => new SpaceWallDto(
                    Guid.Empty,
                    wall.StartX,
                    wall.StartZ,
                    wall.EndX,
                    wall.EndZ,
                    SpaceWallPerimeterBuilder.standard_wall_thickness_centimeters,
                    space.Height,
                    []))
                .ToList();
            return Result<IReadOnlyList<SpaceWallDto>>.Success(perimeter_walls);
        }

        return Result<IReadOnlyList<SpaceWallDto>>.Success(
            SpaceOpeningMapper.Map(walls, doors));
    }
}
