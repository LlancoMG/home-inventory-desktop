using HomeInventory.Application.Common;
using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Spaces;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record UpdateSpaceCommand(
    Guid SpaceId,
    string Name,
    string? Description = null,
    decimal? PositionX = null,
    decimal? PositionY = null,
    decimal? PositionZ = null,
    decimal? Width = null,
    decimal? Height = null,
    decimal? Depth = null,
    decimal? RotationYDegrees = null,
    string? Color = null,
    int? SortOrder = null,
    long? ExpectedVersion = null,
    SpaceShapeKind? ShapeKind = null,
    string? ShapePoints = null);

public sealed class UpdateSpaceHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public UpdateSpaceHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result<long>> HandleAsync(UpdateSpaceCommand command, CancellationToken cancellation_token = default)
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

        var existing_walls = await _db_context.SpaceWalls
            .Where(wall => wall.SpaceId == space.Id)
            .OrderBy(wall => wall.SortOrder)
            .ToListAsync(cancellation_token);
        var update_standard_perimeter = SpaceWallPerimeterBuilder.Matches(space, existing_walls);
        var existing_wall_ids = existing_walls.Select(wall => wall.Id).ToHashSet();
        List<SpaceDoor> existing_doors = existing_wall_ids.Count == 0
            ? []
            : await _db_context.SpaceDoors
                .Where(door => existing_wall_ids.Contains(door.WallId))
                .ToListAsync(cancellation_token);

        var details_result = space.UpdateDetails(
            command.Name,
            command.Description ?? space.Description,
            command.SortOrder ?? space.SortOrder,
            _clock.UtcNow);

        if (!details_result.IsSuccess)
        {
            return Result<long>.Failure(new Error(details_result.Error!.Code, details_result.Error.Message, ErrorType.Validation));
        }

        var position = new Position3D(
            command.PositionX ?? space.PositionX,
            command.PositionY ?? space.PositionY,
            command.PositionZ ?? space.PositionZ);

        var dimensions_result = Dimensions.Create(
            command.Width ?? space.Width,
            command.Height ?? space.Height,
            command.Depth ?? space.Depth);

        if (!dimensions_result.IsSuccess)
        {
            return Result<long>.Failure(new Error(dimensions_result.Error!.Code, dimensions_result.Error.Message, ErrorType.Validation));
        }

        var layout_result = space.UpdateLayout(
            position,
            dimensions_result.Value!,
            command.RotationYDegrees ?? space.RotationYDegrees,
            command.Color ?? space.Color,
            _clock.UtcNow);

        if (!layout_result.IsSuccess)
        {
            return Result<long>.Failure(new Error(layout_result.Error!.Code, layout_result.Error.Message, ErrorType.Validation));
        }

        if (command.ShapeKind is SpaceShapeKind shape_kind)
        {
            var shape_result = space.UpdateShape(shape_kind, command.ShapePoints, _clock.UtcNow);
            if (!shape_result.IsSuccess)
            {
                return Result<long>.Failure(new Error(shape_result.Error!.Code, shape_result.Error.Message, ErrorType.Validation));
            }
        }

        if (update_standard_perimeter)
        {
            var perimeter = SpaceWallPerimeterBuilder.Build(space);
            if (existing_doors.Count > 0 && perimeter.Count != existing_walls.Count)
            {
                return Result<long>.Failure(new Error(
                    "Space.OpeningsRequireSamePerimeter",
                    "Quita las puertas o aberturas antes de cambiar la cantidad de lados de la habitación.",
                    ErrorType.Validation));
            }

            var rebuilt_walls = new List<(SpaceWall Wall, IReadOnlyList<SpaceDoor> Doors)>();
            for (var index = 0; index < perimeter.Count; index++)
            {
                var segment = perimeter[index];
                var wall_result = SpaceWall.Create(
                    _db_context.HouseholdId,
                    space.Id,
                    segment.StartX,
                    segment.StartZ,
                    segment.EndX,
                    segment.EndZ,
                    SpaceWallPerimeterBuilder.standard_wall_thickness_centimeters,
                    space.Height,
                    index);
                if (!wall_result.IsSuccess)
                {
                    return Result<long>.Failure(
                        new Error(wall_result.Error!.Code, wall_result.Error.Message, ErrorType.Validation));
                }

                var doors = new List<SpaceDoor>();
                foreach (var old_door in existing_doors.Where(door =>
                    existing_walls.FindIndex(wall => wall.Id == door.WallId) == index))
                {
                    var door_result = SpaceDoor.Create(
                        _db_context.HouseholdId,
                        wall_result.Value!,
                        old_door.OffsetCentimeters,
                        old_door.Width,
                        old_door.Height,
                        old_door.IsOpening);
                    if (!door_result.IsSuccess)
                    {
                        return Result<long>.Failure(
                            new Error(door_result.Error!.Code, door_result.Error.Message, ErrorType.Validation));
                    }

                    doors.Add(door_result.Value!);
                }

                rebuilt_walls.Add((wall_result.Value!, doors));
            }

            _db_context.SpaceDoors.RemoveRange(existing_doors);
            _db_context.SpaceWalls.RemoveRange(existing_walls);
            foreach (var (wall, doors) in rebuilt_walls)
            {
                _db_context.SpaceWalls.Add(wall);
                _db_context.SpaceDoors.AddRange(doors);
            }
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<long>.Success(space.Version);
    }
}
