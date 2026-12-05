using HomeInventory.Domain.Spaces;

namespace HomeInventory.Application.Spaces;

/// <summary>
/// Convierte las paredes y puertas persistidas al contrato que consumen el
/// plano 2D, la vista 3D y la API.
/// </summary>
public static class SpaceOpeningMapper
{
    public static IReadOnlyList<SpaceWallDto> Map(
        IEnumerable<SpaceWall> walls,
        IEnumerable<SpaceDoor> doors)
    {
        var doors_by_wall = doors
            .GroupBy(door => door.WallId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<SpaceDoorDto>)group
                    .OrderBy(door => door.OffsetCentimeters)
                    .Select(door => new SpaceDoorDto(
                        door.Id,
                        door.OffsetCentimeters,
                        door.Width,
                        door.Height,
                        door.IsOpening))
                    .ToList());

        return walls
            .OrderBy(wall => wall.SortOrder)
            .ThenBy(wall => wall.Id)
            .Select(wall => new SpaceWallDto(
                wall.Id,
                wall.StartX,
                wall.StartZ,
                wall.EndX,
                wall.EndZ,
                wall.Thickness,
                wall.Height,
                doors_by_wall.TryGetValue(wall.Id, out var wall_doors)
                    ? wall_doors
                    : []))
            .ToList();
    }
}
