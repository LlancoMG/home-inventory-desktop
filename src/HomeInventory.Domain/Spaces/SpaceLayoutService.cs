using HomeInventory.Domain.Common;
using HomeInventory.Domain.Common.ValueObjects;

namespace HomeInventory.Domain.Spaces;

public sealed record AbsoluteSpaceLayout(Space Space, Position3D AbsolutePosition);

public sealed class SpaceLayoutService
{
    public DomainResult<IReadOnlyList<AbsoluteSpaceLayout>> CalculateAbsolutePositions(IEnumerable<Space> spaces)
    {
        var spaces_by_id = spaces.ToDictionary(space => space.Id);
        var absolute_positions = new Dictionary<Guid, Position3D>();
        var visiting_ids = new HashSet<Guid>();
        var layouts = new List<AbsoluteSpaceLayout>();

        foreach (var space in spaces_by_id.Values.OrderBy(space => space.Name))
        {
            var position_result = CalculatePosition(space, spaces_by_id, absolute_positions, visiting_ids);
            if (!position_result.IsSuccess)
            {
                return DomainResult<IReadOnlyList<AbsoluteSpaceLayout>>.Failure(position_result.Error!.Code, position_result.Error.Message);
            }

            layouts.Add(new AbsoluteSpaceLayout(space, position_result.Value!));
        }

        return DomainResult<IReadOnlyList<AbsoluteSpaceLayout>>.Success(layouts);
    }

    private static DomainResult<Position3D> CalculatePosition(
        Space space,
        IReadOnlyDictionary<Guid, Space> spaces_by_id,
        IDictionary<Guid, Position3D> absolute_positions,
        ISet<Guid> visiting_ids)
    {
        if (absolute_positions.TryGetValue(space.Id, out var known_position))
        {
            return DomainResult<Position3D>.Success(known_position);
        }

        if (!visiting_ids.Add(space.Id))
        {
            return DomainResult<Position3D>.Failure("Space.CycleDetected", "La jerarquía de espacios contiene un ciclo.");
        }

        var absolute_position = space.Position;
        if (space.ParentId is Guid parent_id)
        {
            if (!spaces_by_id.TryGetValue(parent_id, out var parent_space))
            {
                return DomainResult<Position3D>.Failure("Space.ParentNotFound", "No se encontró el padre de un espacio.");
            }

            var parent_position_result = CalculatePosition(parent_space, spaces_by_id, absolute_positions, visiting_ids);
            if (!parent_position_result.IsSuccess)
            {
                return parent_position_result;
            }

            absolute_position = parent_position_result.Value!.Add(space.Position);
        }

        visiting_ids.Remove(space.Id);
        absolute_positions[space.Id] = absolute_position;
        return DomainResult<Position3D>.Success(absolute_position);
    }
}
