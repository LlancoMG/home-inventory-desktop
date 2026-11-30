using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Geometría común de las paredes persistidas: longitud, tramos macizos entre
/// puertas y puntos sobre la pared. La comparten el plano 2D y la escena 3D.
/// </summary>
public static class SpaceOpeningGeometry
{
    public static decimal Length(SpaceWallDto wall) =>
        SpaceOpeningRules.CalculateLength(wall.StartX, wall.StartZ, wall.EndX, wall.EndZ);

    public static IReadOnlyList<(decimal Start, decimal End)> GetSolidSegments(SpaceWallDto wall)
    {
        var length = Length(wall);
        var openings = wall.Doors
            .Select(door => (
                Start: Math.Clamp(door.OffsetCentimeters, 0, length),
                End: Math.Clamp(door.OffsetCentimeters + door.Width, 0, length)))
            .Where(opening => opening.End > opening.Start)
            .OrderBy(opening => opening.Start)
            .ToList();

        var segments = new List<(decimal Start, decimal End)>();
        var cursor = 0m;
        foreach (var opening in openings)
        {
            if (opening.Start > cursor)
            {
                segments.Add((cursor, opening.Start));
            }

            cursor = Math.Max(cursor, opening.End);
        }

        if (cursor < length)
        {
            segments.Add((cursor, length));
        }

        return segments;
    }

    /// <summary>Punto de la pared a la distancia indicada desde su inicio.</summary>
    public static (decimal X, decimal Z) PointAt(SpaceWallDto wall, decimal offset)
    {
        var length = Length(wall);
        if (length <= 0)
        {
            return (wall.StartX, wall.StartZ);
        }

        var ratio = offset / length;
        return (
            wall.StartX + ((wall.EndX - wall.StartX) * ratio),
            wall.StartZ + ((wall.EndZ - wall.StartZ) * ratio));
    }
}
