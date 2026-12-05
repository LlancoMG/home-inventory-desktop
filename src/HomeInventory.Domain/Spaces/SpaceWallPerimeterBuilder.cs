namespace HomeInventory.Domain.Spaces;

public readonly record struct SpaceWallSegment(
    decimal StartX,
    decimal StartZ,
    decimal EndX,
    decimal EndZ);

/// <summary>Construye paredes estándar a partir del contorno de una habitación.</summary>
public static class SpaceWallPerimeterBuilder
{
    public const decimal standard_wall_thickness_centimeters = 8;
    private const double target_ellipse_segment_length_centimeters = 25;
    private const int ellipse_sample_count = 4096;
    private const int maximum_ellipse_segments = 64;

    public static IReadOnlyList<SpaceWallSegment> Build(Space space)
    {
        ArgumentNullException.ThrowIfNull(space);
        if (space.Type != SpaceType.Room || space.Width <= 0 || space.Depth <= 0)
        {
            return [];
        }

        var points = space.ShapeKind switch
        {
            SpaceShapeKind.Rectangle =>
            [
                (0m, 0m),
                (space.Width, 0m),
                (space.Width, space.Depth),
                (0m, space.Depth)
            ],
            SpaceShapeKind.Ellipse => BuildEllipse(space.Width, space.Depth),
            SpaceShapeKind.Polygon => SpaceShape.Parse(space.ShapePoints)
                .Select(point => (
                    Math.Round(point.X * space.Width, 4),
                    Math.Round(point.Y * space.Depth, 4)))
                .ToList(),
            _ => []
        };

        if (points.Count < SpaceShape.minimum_points)
        {
            return [];
        }

        var walls = new List<SpaceWallSegment>(points.Count);
        for (var index = 0; index < points.Count; index++)
        {
            var start = points[index];
            var end = points[(index + 1) % points.Count];
            if (start != end)
            {
                walls.Add(new SpaceWallSegment(start.Item1, start.Item2, end.Item1, end.Item2));
            }
        }

        return walls;
    }

    public static bool Matches(Space space, IReadOnlyList<SpaceWall> walls)
    {
        var perimeter = Build(space);
        if (perimeter.Count != walls.Count)
        {
            return false;
        }

        var ordered_walls = walls.OrderBy(wall => wall.SortOrder).ToList();
        for (var index = 0; index < perimeter.Count; index++)
        {
            var expected = perimeter[index];
            var actual = ordered_walls[index];
            if (actual.StartX != expected.StartX
                || actual.StartZ != expected.StartZ
                || actual.EndX != expected.EndX
                || actual.EndZ != expected.EndZ
                || actual.Thickness != standard_wall_thickness_centimeters
                || actual.Height != space.Height)
            {
                return false;
            }
        }

        return true;
    }

    private static List<(decimal X, decimal Z)> BuildEllipse(decimal width, decimal depth)
    {
        var samples = new (double X, double Z)[ellipse_sample_count + 1];
        var cumulative_lengths = new double[ellipse_sample_count + 1];
        var radius_x = (double)width / 2;
        var radius_z = (double)depth / 2;
        var center_x = radius_x;
        var center_z = radius_z;

        for (var index = 0; index <= ellipse_sample_count; index++)
        {
            var angle = 2 * Math.PI * index / ellipse_sample_count;
            samples[index] = (
                center_x + (radius_x * Math.Cos(angle)),
                center_z + (radius_z * Math.Sin(angle)));

            if (index > 0)
            {
                var previous = samples[index - 1];
                var current = samples[index];
                var delta_x = current.X - previous.X;
                var delta_z = current.Z - previous.Z;
                cumulative_lengths[index] = cumulative_lengths[index - 1]
                    + Math.Sqrt((delta_x * delta_x) + (delta_z * delta_z));
            }
        }

        var perimeter_length = cumulative_lengths[ellipse_sample_count];
        var segment_count = Math.Clamp(
            (int)Math.Ceiling(perimeter_length / target_ellipse_segment_length_centimeters),
            4,
            maximum_ellipse_segments);
        var result = new List<(decimal X, decimal Z)>(segment_count);
        var sample_index = 0;

        for (var index = 0; index < segment_count; index++)
        {
            var target_length = perimeter_length * index / segment_count;
            while (sample_index < ellipse_sample_count - 1
                && cumulative_lengths[sample_index + 1] < target_length)
            {
                sample_index++;
            }

            var start_length = cumulative_lengths[sample_index];
            var sample_length = cumulative_lengths[sample_index + 1] - start_length;
            var ratio = sample_length <= 0
                ? 0
                : (target_length - start_length) / sample_length;
            var start = samples[sample_index];
            var end = samples[sample_index + 1];
            result.Add((
                Math.Round((decimal)(start.X + ((end.X - start.X) * ratio)), 4),
                Math.Round((decimal)(start.Z + ((end.Z - start.Z) * ratio)), 4)));
        }

        return result;
    }
}
