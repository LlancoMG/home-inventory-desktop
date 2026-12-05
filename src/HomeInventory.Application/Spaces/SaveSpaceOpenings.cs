using HomeInventory.Application.Common;
using HomeInventory.Domain.Common;
using HomeInventory.Domain.Spaces;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record SpaceDoorInput(
    decimal OffsetCentimeters,
    decimal Width,
    decimal Height,
    bool IsOpening = false);

public sealed record SpaceWallInput(
    decimal StartX,
    decimal StartZ,
    decimal EndX,
    decimal EndZ,
    decimal Thickness,
    decimal Height,
    IReadOnlyList<SpaceDoorInput>? Doors = null);

/// <summary>
/// Reemplaza las paredes y puertas de un espacio. El editor envía el conjunto
/// completo, así la operación es idempotente y no necesita ids temporales.
/// </summary>
public sealed record SaveSpaceOpeningsCommand(
    Guid SpaceId,
    IReadOnlyList<SpaceWallInput> Walls);

public sealed class SaveSpaceOpeningsHandler
{
    private readonly IAppDbContext _db_context;

    public SaveSpaceOpeningsHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result> HandleAsync(
        SaveSpaceOpeningsCommand command,
        CancellationToken cancellation_token = default)
    {
        var space = await _db_context.Spaces
            .FirstOrDefaultAsync(candidate => candidate.Id == command.SpaceId, cancellation_token);
        if (space is null)
        {
            return Result.Failure(SpaceErrors.NotFound);
        }

        var new_walls = new List<(SpaceWall Wall, IReadOnlyList<SpaceDoor> Doors)>();
        for (var index = 0; index < command.Walls.Count; index++)
        {
            var input = command.Walls[index];
            var wall_result = SpaceWall.Create(
                _db_context.HouseholdId,
                command.SpaceId,
                input.StartX,
                input.StartZ,
                input.EndX,
                input.EndZ,
                input.Thickness,
                input.Height,
                index);

            if (!wall_result.IsSuccess)
            {
                return Result.Failure(ToValidationError(wall_result.Error!));
            }

            var wall = wall_result.Value!;
            var doors = new List<SpaceDoor>();
            foreach (var door_input in input.Doors ?? [])
            {
                var door_result = SpaceDoor.Create(
                    _db_context.HouseholdId,
                    wall,
                    door_input.OffsetCentimeters,
                    door_input.Width,
                    door_input.Height,
                    door_input.IsOpening);

                if (!door_result.IsSuccess)
                {
                    return Result.Failure(ToValidationError(door_result.Error!));
                }

                doors.Add(door_result.Value!);
            }

            new_walls.Add((wall, doors));
        }

        var previous_walls = await _db_context.SpaceWalls
            .Where(wall => wall.SpaceId == command.SpaceId)
            .ToListAsync(cancellation_token);

        var previous_wall_ids = previous_walls.Select(wall => wall.Id).ToHashSet();
        var previous_doors = await _db_context.SpaceDoors
            .Where(door => previous_wall_ids.Contains(door.WallId))
            .ToListAsync(cancellation_token);

        _db_context.SpaceDoors.RemoveRange(previous_doors);
        _db_context.SpaceWalls.RemoveRange(previous_walls);

        foreach (var (wall, doors) in new_walls)
        {
            _db_context.SpaceWalls.Add(wall);
            _db_context.SpaceDoors.AddRange(doors);
        }

        space.MarkWallPerimeterInitialized();
        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }

    private static Error ToValidationError(DomainError error) =>
        new(error.Code, error.Message, ErrorType.Validation);
}
