using HomeInventory.Application.Common;
using HomeInventory.Domain.Spaces;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record GetSpaceLayoutQuery(Guid? RootSpaceId = null);

public sealed class GetSpaceLayoutHandler
{
    private readonly IAppDbContext _db_context;
    private readonly SpaceLayoutService _layout_service;

    public GetSpaceLayoutHandler(IAppDbContext db_context, SpaceLayoutService layout_service)
    {
        _db_context = db_context;
        _layout_service = layout_service;
    }

    public async Task<Result<IReadOnlyList<SpaceLayoutItemDto>>> HandleAsync(
        GetSpaceLayoutQuery query,
        CancellationToken cancellation_token = default)
    {
        var spaces = await _db_context.Spaces
            .AsNoTracking()
            .ToListAsync(cancellation_token);

        var walls = await _db_context.SpaceWalls
            .AsNoTracking()
            .ToListAsync(cancellation_token);

        var doors = await _db_context.SpaceDoors
            .AsNoTracking()
            .ToListAsync(cancellation_token);

        var walls_by_space = walls
            .GroupBy(wall => wall.SpaceId)
            .ToDictionary(
                group => group.Key,
                group => SpaceOpeningMapper.Map(group, doors));

        if (spaces.Count == 0)
        {
            return Result<IReadOnlyList<SpaceLayoutItemDto>>.Success([]);
        }

        var layout_result = _layout_service.CalculateAbsolutePositions(spaces);
        if (!layout_result.IsSuccess)
        {
            return Result<IReadOnlyList<SpaceLayoutItemDto>>.Failure(
                new Error(layout_result.Error!.Code, layout_result.Error.Message, ErrorType.Conflict));
        }

        IEnumerable<AbsoluteSpaceLayout> layouts = layout_result.Value!;

        if (query.RootSpaceId is Guid root_id)
        {
            var lookup = spaces.ToLookup(s => s.ParentId);
            var include_ids = new HashSet<Guid> { root_id };

            void CollectDescendants(Guid current_id)
            {
                foreach (var child in lookup[current_id])
                {
                    if (include_ids.Add(child.Id))
                    {
                        CollectDescendants(child.Id);
                    }
                }
            }

            CollectDescendants(root_id);

            layouts = layouts.Where(l => include_ids.Contains(l.Space.Id));
        }

        var result = layouts
            .Select(l =>
            {
                var item = new SpaceLayoutItemDto(
                    l.Space.Id,
                    l.Space.ParentId,
                    l.Space.Type,
                    l.Space.Name,
                    l.Space.Color,
                    l.AbsolutePosition.X,
                    l.AbsolutePosition.Y,
                    l.AbsolutePosition.Z,
                    l.Space.Width,
                    l.Space.Height,
                    l.Space.Depth,
                    l.Space.RotationYDegrees,
                    l.Space.ShapeKind,
                    l.Space.ShapePoints);

                if (walls_by_space.TryGetValue(l.Space.Id, out var space_walls))
                {
                    return item with { Walls = space_walls };
                }

                IReadOnlyList<SpaceWallDto> perimeter_walls = l.Space.WallPerimeterInitialized
                    ? []
                    : SpaceWallPerimeterBuilder.Build(l.Space)
                    .Select(wall => new SpaceWallDto(
                        Guid.Empty,
                        wall.StartX,
                        wall.StartZ,
                        wall.EndX,
                        wall.EndZ,
                        SpaceWallPerimeterBuilder.standard_wall_thickness_centimeters,
                        l.Space.Height,
                        []))
                    .ToList();
                return perimeter_walls.Count > 0
                    ? item with { Walls = perimeter_walls }
                    : item;
            })
            .OrderBy(l => l.Name)
            .ToList();

        return Result<IReadOnlyList<SpaceLayoutItemDto>>.Success(result);
    }
}
