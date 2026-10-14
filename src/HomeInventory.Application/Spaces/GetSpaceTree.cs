using HomeInventory.Application.Common;
using HomeInventory.Domain.Spaces;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record GetSpaceTreeQuery(Guid? RootSpaceId = null);

public sealed class GetSpaceTreeHandler
{
    private readonly IAppDbContext _db_context;

    public GetSpaceTreeHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<IReadOnlyList<SpaceTreeItemDto>>> HandleAsync(
        GetSpaceTreeQuery query,
        CancellationToken cancellation_token = default)
    {
        var spaces = await _db_context.Spaces
            .AsNoTracking()
            .ToListAsync(cancellation_token);

        var lookup = spaces.ToLookup(s => s.ParentId);

        IReadOnlyList<SpaceTreeItemDto> BuildNodes(Guid? parent_id)
        {
            return lookup[parent_id]
                .OrderBy(s => s.SortOrder)
                .ThenBy(s => s.Name)
                .Select(s => new SpaceTreeItemDto(
                    s.Id,
                    s.ParentId,
                    s.Type,
                    s.Name,
                    s.Color,
                    s.SortOrder,
                    BuildNodes(s.Id)))
                .ToList();
        }

        if (query.RootSpaceId is Guid root_id)
        {
            var root_space = spaces.FirstOrDefault(s => s.Id == root_id);
            if (root_space is null)
            {
                return Result<IReadOnlyList<SpaceTreeItemDto>>.Failure(SpaceErrors.NotFound);
            }

            var single_root_node = new SpaceTreeItemDto(
                root_space.Id,
                root_space.ParentId,
                root_space.Type,
                root_space.Name,
                root_space.Color,
                root_space.SortOrder,
                BuildNodes(root_space.Id));

            return Result<IReadOnlyList<SpaceTreeItemDto>>.Success([single_root_node]);
        }

        var root_nodes = BuildNodes(null);
        return Result<IReadOnlyList<SpaceTreeItemDto>>.Success(root_nodes);
    }
}
