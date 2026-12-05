using System.Windows;
using System.Windows.Media;
using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

public sealed record PlanBoundarySegment(double X1, double Y1, double X2, double Y2);

/// <summary>Construye los bordes 2D de habitaciones respetando los huecos compartidos.</summary>
public static class PlanRoomBoundaryBuilder
{
    public const double match_tolerance_centimeters = 0.5;
    private const double ellipse_match_tolerance_centimeters = 1.5;
    private const int ellipse_segments = 96;

    public static IReadOnlyList<PlanBoundarySegment> BuildSegments(
        PlanDoorRoom room,
        IReadOnlyList<PlanDoorRoom> rooms,
        double scale)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(rooms);
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        if (room.Type != SpaceType.Room || room.Width <= 0 || room.Depth <= 0)
        {
            return [];
        }

        var result = new List<PlanBoundarySegment>();
        var openings = GetOpenings(rooms);
        foreach (var edge in GetBoundary(room))
        {
            var edge_start = ToWorld(room, edge.StartX, edge.StartZ);
            var edge_end = ToWorld(room, edge.EndX, edge.EndZ);
            var edge_x = edge_end.X - edge_start.X;
            var edge_z = edge_end.Z - edge_start.Z;
            var edge_length = Length(edge_x, edge_z);
            if (edge_length <= 0)
            {
                continue;
            }

            var overlaps = openings
                .Select(opening => GetOverlap(
                    edge_start,
                    edge_x,
                    edge_z,
                    edge_length,
                    opening,
                    room.SpaceId == opening.RoomId && room.ShapeKind == SpaceShapeKind.Ellipse
                        ? ellipse_match_tolerance_centimeters
                        : match_tolerance_centimeters))
                .Where(overlap => overlap.End > overlap.Start)
                .OrderBy(overlap => overlap.Start)
                .ToList();

            var cursor = 0d;
            foreach (var opening in overlaps)
            {
                if (opening.Start > cursor)
                {
                    AddSegment(result, edge, cursor, opening.Start, edge_length, scale);
                }

                cursor = Math.Max(cursor, opening.End);
            }

            if (cursor < edge_length)
            {
                AddSegment(result, edge, cursor, edge_length, edge_length, scale);
            }
        }

        return result;
    }

    public static Geometry BuildGeometry(
        PlanDoorRoom room,
        IReadOnlyList<PlanDoorRoom> rooms,
        double scale)
    {
        var geometry = new GeometryGroup();
        foreach (var segment in BuildSegments(room, rooms, scale))
        {
            geometry.Children.Add(new LineGeometry(
                new Point(segment.X1, segment.Y1),
                new Point(segment.X2, segment.Y2)));
        }

        geometry.Freeze();
        return geometry;
    }

    private static void AddSegment(
        ICollection<PlanBoundarySegment> segments,
        BoundaryEdge edge,
        double start,
        double end,
        double edge_length,
        double scale)
    {
        var start_ratio = start / edge_length;
        var end_ratio = end / edge_length;
        var start_x = edge.StartX + ((edge.EndX - edge.StartX) * start_ratio);
        var start_z = edge.StartZ + ((edge.EndZ - edge.StartZ) * start_ratio);
        var end_x = edge.StartX + ((edge.EndX - edge.StartX) * end_ratio);
        var end_z = edge.StartZ + ((edge.EndZ - edge.StartZ) * end_ratio);
        segments.Add(new PlanBoundarySegment(
            start_x * scale,
            start_z * scale,
            end_x * scale,
            end_z * scale));
    }

    private static IReadOnlyList<BoundaryEdge> GetBoundary(PlanDoorRoom room)
    {
        var width = (double)room.Width;
        var depth = (double)room.Depth;
        var points = room.ShapeKind switch
        {
            SpaceShapeKind.Polygon when SpaceShape.Parse(room.ShapePoints) is { Count: >= 3 } polygon =>
                polygon.Select(point => ((double)point.X * width, (double)point.Y * depth)).ToList(),
            SpaceShapeKind.Ellipse => BuildEllipse(width, depth),
            _ => [(0d, 0d), (width, 0d), (width, depth), (0d, depth)]
        };

        var edges = new List<BoundaryEdge>(points.Count);
        for (var index = 0; index < points.Count; index++)
        {
            var start = points[index];
            var end = points[(index + 1) % points.Count];
            if (Length(end.Item1 - start.Item1, end.Item2 - start.Item2) > 0)
            {
                edges.Add(new BoundaryEdge(start.Item1, start.Item2, end.Item1, end.Item2));
            }
        }

        return edges;
    }

    private static List<(double X, double Z)> BuildEllipse(double width, double depth)
    {
        var points = new List<(double X, double Z)>(ellipse_segments);
        for (var index = 0; index < ellipse_segments; index++)
        {
            var angle = 2 * Math.PI * index / ellipse_segments;
            points.Add((
                width / 2 + ((width / 2) * Math.Cos(angle)),
                depth / 2 + ((depth / 2) * Math.Sin(angle))));
        }

        return points;
    }

    private static IReadOnlyList<OpeningSegment> GetOpenings(IReadOnlyList<PlanDoorRoom> rooms)
    {
        var openings = new List<OpeningSegment>();
        foreach (var room in rooms.Where(candidate => candidate.Type == SpaceType.Room))
        {
            foreach (var wall in room.Walls)
            {
                var wall_length = SpaceOpeningGeometry.Length(wall);
                if (wall_length <= 0)
                {
                    continue;
                }

                foreach (var door in wall.Doors)
                {
                    var start = Math.Clamp(door.OffsetCentimeters, 0, wall_length);
                    var end = Math.Clamp(door.OffsetCentimeters + door.Width, 0, wall_length);
                    if (end <= start)
                    {
                        continue;
                    }

                    var local_start = SpaceOpeningGeometry.PointAt(wall, start);
                    var local_end = SpaceOpeningGeometry.PointAt(wall, end);
                    var world_start = ToWorld(room, (double)local_start.X, (double)local_start.Z);
                    var world_end = ToWorld(room, (double)local_end.X, (double)local_end.Z);
                    openings.Add(new OpeningSegment(
                        room.SpaceId,
                        world_start.X,
                        world_start.Z,
                        world_end.X,
                        world_end.Z));
                }
            }
        }

        return openings;
    }

    private static Overlap GetOverlap(
        (double X, double Z) edge_start,
        double edge_x,
        double edge_z,
        double edge_length,
        OpeningSegment opening,
        double match_tolerance)
    {
        var start_x = opening.StartX - edge_start.X;
        var start_z = opening.StartZ - edge_start.Z;
        var end_x = opening.EndX - edge_start.X;
        var end_z = opening.EndZ - edge_start.Z;
        var start_distance = Math.Abs((edge_x * start_z) - (edge_z * start_x)) / edge_length;
        var end_distance = Math.Abs((edge_x * end_z) - (edge_z * end_x)) / edge_length;
        if (start_distance > match_tolerance
            || end_distance > match_tolerance)
        {
            return new Overlap(0, 0);
        }

        var start = ((start_x * edge_x) + (start_z * edge_z)) / edge_length;
        var end = ((end_x * edge_x) + (end_z * edge_z)) / edge_length;
        return new Overlap(
            Math.Max(0, Math.Min(start, end)),
            Math.Min(edge_length, Math.Max(start, end)));
    }

    private static (double X, double Z) ToWorld(PlanDoorRoom room, double local_x, double local_z)
    {
        var radians = (double)room.RotationYDegrees * Math.PI / 180d;
        var cosine = Math.Cos(radians);
        var sine = Math.Sin(radians);
        var center_x = (double)room.PositionX + ((double)room.Width / 2);
        var center_z = (double)room.PositionZ + ((double)room.Depth / 2);
        var offset_x = local_x - ((double)room.Width / 2);
        var offset_z = local_z - ((double)room.Depth / 2);
        return (
            center_x + (offset_x * cosine) - (offset_z * sine),
            center_z + (offset_x * sine) + (offset_z * cosine));
    }

    private static double Length(double x, double z) => Math.Sqrt((x * x) + (z * z));

    private readonly record struct BoundaryEdge(double StartX, double StartZ, double EndX, double EndZ);

    private readonly record struct OpeningSegment(
        Guid RoomId,
        double StartX,
        double StartZ,
        double EndX,
        double EndZ);

    private readonly record struct Overlap(double Start, double End);
}
