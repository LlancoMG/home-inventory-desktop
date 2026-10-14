using HomeInventory.Domain.Spaces;

namespace HomeInventory.Application.Spaces;

public sealed record SpaceTreeNode(Space Space, IReadOnlyList<SpaceTreeNode> Children);

public sealed class SpaceCatalog
{
    private readonly ISpaceStore _space_store;

    public SpaceCatalog(ISpaceStore space_store)
    {
        _space_store = space_store;
    }

    public IReadOnlyList<SpaceTreeNode> BuildTree()
    {
        var spaces_by_parent = _space_store.Spaces.ToLookup(space => space.ParentId);

        return BuildChildren(null, spaces_by_parent);
    }

    private static IReadOnlyList<SpaceTreeNode> BuildChildren(Guid? parent_id, ILookup<Guid?, Space> spaces_by_parent)
    {
        return spaces_by_parent[parent_id]
            .OrderBy(space => space.Name)
            .Select(space => new SpaceTreeNode(space, BuildChildren(space.Id, spaces_by_parent)))
            .ToList();
    }
}
