using HomeInventory.Application.Common;
using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Spaces;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

/// <summary>Duplica un espacio con un nombre nuevo.</summary>
public sealed record DuplicateSpaceCommand(Guid SourceSpaceId, string NewName);

/// <summary>
/// CU de duplicado de espacios: copia el espacio elegido y todos sus
/// subespacios (medidas, giro, color, figura, paredes, puertas y aberturas),
/// pero no los artículos ni sus lotes. La copia queda en el mismo contenedor,
/// junto al original, en el primer lugar libre que encuentra
/// <see cref="SpacePlacementPlanner"/>. Los subespacios conservan su posición
/// relativa dentro de la copia.
/// </summary>
public sealed class DuplicateSpaceHandler
{
    /// <summary>Separación entre el original y la copia cuando hay lugar al lado.</summary>
    public const decimal duplicate_gap_centimeters = 10m;

    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public DuplicateSpaceHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<Guid>> HandleAsync(
        DuplicateSpaceCommand command,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrWhiteSpace(command.NewName))
        {
            return Result<Guid>.Failure(SpaceErrors.NameRequired);
        }

        var spaces = await _db_context.Spaces.ToListAsync(cancellation_token);
        var source = spaces.FirstOrDefault(space => space.Id == command.SourceSpaceId);
        if (source is null)
        {
            return Result<Guid>.Failure(SpaceErrors.NotFound);
        }

        if (source.ParentId is not Guid parent_id
            || spaces.FirstOrDefault(space => space.Id == parent_id) is not { } parent)
        {
            // Un hogar no tiene contenedor donde dejar la copia.
            return Result<Guid>.Failure(SpaceErrors.InvalidParent);
        }

        var children_by_parent = spaces
            .Where(space => space.ParentId is not null)
            .ToLookup(space => space.ParentId!.Value);
        var (position_x, position_z) = FindDuplicatePosition(source, parent, children_by_parent[parent.Id]);

        var copies = new List<(Space Source, Space Copy)>();
        var root_result = CopySpace(
            source,
            command.NewName,
            parent,
            new Position3D(position_x, source.PositionY, position_z));
        if (root_result.IsFailure)
        {
            return Result<Guid>.Failure(root_result.Error!);
        }

        copies.Add((source, root_result.Value!));
        var visited = new HashSet<Guid> { source.Id };
        var pending = new Queue<(Space Source, Space Copy)>(copies);
        while (pending.TryDequeue(out var pair))
        {
            foreach (var child in children_by_parent[pair.Source.Id].OrderBy(space => space.SortOrder))
            {
                if (!visited.Add(child.Id))
                {
                    continue;
                }

                var child_result = CopySpace(child, child.Name, pair.Copy, child.Position);
                if (child_result.IsFailure)
                {
                    return Result<Guid>.Failure(child_result.Error!);
                }

                copies.Add((child, child_result.Value!));
                pending.Enqueue((child, child_result.Value!));
            }
        }

        var walls_result = await CopyWallsAsync(copies, cancellation_token);
        if (walls_result.IsFailure)
        {
            return Result<Guid>.Failure(walls_result.Error!);
        }

        await _db_context.Spaces.AddRangeAsync(copies.Select(pair => pair.Copy), cancellation_token);
        await _db_context.SpaceWalls.AddRangeAsync(walls_result.Value!.Walls, cancellation_token);
        await _db_context.SpaceDoors.AddRangeAsync(walls_result.Value.Doors, cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<Guid>.Success(root_result.Value!.Id);
    }

    /// <summary>
    /// Prefiere dejar la copia a la derecha del original; si no hay lugar,
    /// busca el hueco libre más cercano dentro del contenedor.
    /// </summary>
    private static (decimal X, decimal Z) FindDuplicatePosition(
        Space source,
        Space parent,
        IEnumerable<Space> siblings)
    {
        var occupied = siblings
            .Select(space => new SpacePlacementRect(
                space.PositionX,
                space.PositionZ,
                space.Width,
                space.Depth))
            .ToList();
        return SpacePlacementPlanner.FindPlacement(
            source.PositionX + source.Width + duplicate_gap_centimeters,
            source.PositionZ,
            source.Width,
            source.Depth,
            parent.Width > 0 ? parent.Width : null,
            parent.Depth > 0 ? parent.Depth : null,
            occupied);
    }

    private Result<Space> CopySpace(Space source, string name, Space parent, Position3D position)
    {
        var created = Space.Create(
            _current_user.HouseholdId,
            source.Type,
            name,
            parent.Type,
            parent.Id,
            source.Description,
            source.SortOrder);
        if (!created.IsSuccess)
        {
            return Result<Space>.Failure(ToError(created.Error!.Code, created.Error.Message));
        }

        var copy = created.Value!;
        var now = _clock.UtcNow;
        var dimensions = Dimensions.Create(source.Width, source.Height, source.Depth);
        if (!dimensions.IsSuccess)
        {
            return Result<Space>.Failure(ToError(dimensions.Error!.Code, dimensions.Error.Message));
        }

        var layout = copy.UpdateLayout(position, dimensions.Value!, source.RotationYDegrees, source.Color, now);
        if (!layout.IsSuccess)
        {
            return Result<Space>.Failure(ToError(layout.Error!.Code, layout.Error.Message));
        }

        var shape = copy.UpdateShape(source.ShapeKind, source.ShapePoints, now);
        if (!shape.IsSuccess)
        {
            return Result<Space>.Failure(ToError(shape.Error!.Code, shape.Error.Message));
        }

        if (source.WallPerimeterInitialized)
        {
            copy.MarkWallPerimeterInitialized();
        }

        return Result<Space>.Success(copy);
    }

    private async Task<Result<(List<SpaceWall> Walls, List<SpaceDoor> Doors)>> CopyWallsAsync(
        IReadOnlyList<(Space Source, Space Copy)> copies,
        CancellationToken cancellation_token)
    {
        var copy_by_source = copies.ToDictionary(pair => pair.Source.Id, pair => pair.Copy);
        var source_ids = copy_by_source.Keys.ToList();
        var walls = await _db_context.SpaceWalls
            .Where(wall => source_ids.Contains(wall.SpaceId))
            .ToListAsync(cancellation_token);
        var wall_ids = walls.Select(wall => wall.Id).ToList();
        var doors = await _db_context.SpaceDoors
            .Where(door => wall_ids.Contains(door.WallId))
            .ToListAsync(cancellation_token);
        var doors_by_wall = doors.ToLookup(door => door.WallId);

        var new_walls = new List<SpaceWall>(walls.Count);
        var new_doors = new List<SpaceDoor>(doors.Count);
        foreach (var wall in walls.OrderBy(wall => wall.SortOrder))
        {
            var wall_result = SpaceWall.Create(
                _current_user.HouseholdId,
                copy_by_source[wall.SpaceId].Id,
                wall.StartX,
                wall.StartZ,
                wall.EndX,
                wall.EndZ,
                wall.Thickness,
                wall.Height,
                wall.SortOrder);
            if (!wall_result.IsSuccess)
            {
                return Result<(List<SpaceWall>, List<SpaceDoor>)>.Failure(
                    ToError(wall_result.Error!.Code, wall_result.Error.Message));
            }

            new_walls.Add(wall_result.Value!);
            foreach (var door in doors_by_wall[wall.Id])
            {
                var door_result = SpaceDoor.Create(
                    _current_user.HouseholdId,
                    wall_result.Value!,
                    door.OffsetCentimeters,
                    door.Width,
                    door.Height,
                    door.IsOpening);
                if (!door_result.IsSuccess)
                {
                    return Result<(List<SpaceWall>, List<SpaceDoor>)>.Failure(
                        ToError(door_result.Error!.Code, door_result.Error.Message));
                }

                new_doors.Add(door_result.Value!);
            }
        }

        return Result<(List<SpaceWall>, List<SpaceDoor>)>.Success((new_walls, new_doors));
    }

    private static Error ToError(string code, string message) =>
        new(code, message, ErrorType.Validation);
}
