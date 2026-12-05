using System.Windows.Media.Media3D;

namespace HomeInventory.Desktop.Presentation;

/// <summary>Aplica colisiones y ajuste al suelo o a las paredes en el arrastre 3D.</summary>
public static class Scene3DPlacementCalculator
{
    public const double snap_threshold_centimeters = 12;
    public const double surface_clearance_centimeters = 0.25;
    public const int maximum_slide_iterations = 3;
    public const double minimum_motion_centimeters = 0.0001;

    public static Scene3DBox ResolveMove(
        Scene3DBox start,
        Scene3DBox requested,
        IReadOnlyList<Scene3DWallBox> walls,
        double floor_elevation_centimeters = 0,
        bool snap_to_floor = true)
    {
        ArgumentNullException.ThrowIfNull(walls);

        var target = ClampToFloor(requested, floor_elevation_centimeters);
        var current = start;
        var remaining = new Vector3D(
            target.CenterX - start.CenterX,
            target.CenterY - start.CenterY,
            target.CenterZ - start.CenterZ);

        for (var iteration = 0; iteration < maximum_slide_iterations; iteration++)
        {
            if (remaining.Length < minimum_motion_centimeters)
            {
                break;
            }

            var earliest = FindEarliestCollision(current, remaining, walls);
            if (earliest is null)
            {
                current = Translate(current, remaining);
                remaining = default;
                break;
            }

            var collision = earliest.Value;
            var travel = Math.Clamp(collision.Time, 0, 1);
            current = Translate(current, remaining * travel);
            remaining *= 1 - travel;

            var normal = collision.Normal;
            var into_wall = Vector3D.DotProduct(remaining, normal);
            if (into_wall < 0)
            {
                remaining -= normal * into_wall;
            }
        }

        current = ClampToFloor(current, floor_elevation_centimeters);
        if (snap_to_floor)
        {
            current = SnapToFloor(current, floor_elevation_centimeters);
        }

        return SnapToWalls(current, walls);
    }

    private static Scene3DBox ClampToFloor(Scene3DBox box, double floor_elevation)
    {
        var minimum_center_y = floor_elevation + (box.Height / 2);
        return box.CenterY < minimum_center_y
            ? box with { CenterY = minimum_center_y }
            : box;
    }

    private static Scene3DBox SnapToFloor(Scene3DBox box, double floor_elevation)
    {
        var bottom = box.CenterY - (box.Height / 2);
        return bottom - floor_elevation <= snap_threshold_centimeters
            ? box with { CenterY = floor_elevation + (box.Height / 2) }
            : box;
    }

    private static Scene3DBox SnapToWalls(
        Scene3DBox box,
        IReadOnlyList<Scene3DWallBox> walls)
    {
        foreach (var wall in walls)
        {
            if (wall.IsDoor || !OverlapsVertically(box, wall.Box))
            {
                continue;
            }

            var normal = WallNormal(wall);
            var tangent = new Vector3D(-normal.Z, 0, normal.X);
            var offset = new Vector3D(
                box.CenterX - wall.Box.CenterX,
                0,
                box.CenterZ - wall.Box.CenterZ);
            if (Math.Abs(Vector3D.DotProduct(offset, tangent))
                > ProjectionRadius(box, tangent) + ProjectionRadius(wall.Box, tangent))
            {
                continue;
            }

            var signed_distance = Vector3D.DotProduct(offset, normal);
            var side = signed_distance < 0 ? -1 : 1;
            var gap = Math.Abs(signed_distance)
                - ProjectionRadius(box, normal)
                - ProjectionRadius(wall.Box, normal);
            if (gap < 0 || gap > snap_threshold_centimeters)
            {
                continue;
            }

            var correction = (gap - surface_clearance_centimeters) * side;
            var snapped = box with
            {
                CenterX = box.CenterX - (normal.X * correction),
                CenterZ = box.CenterZ - (normal.Z * correction)
            };
            if (!walls.Any(candidate => !candidate.IsDoor && Overlaps(snapped, candidate.Box)))
            {
                box = snapped;
            }
        }

        return box;
    }

    private static Collision? FindEarliestCollision(
        Scene3DBox moving,
        Vector3D delta,
        IReadOnlyList<Scene3DWallBox> walls)
    {
        Collision? earliest = null;
        foreach (var wall in walls)
        {
            if (wall.IsDoor)
            {
                continue;
            }

            var collision = Sweep(moving, delta, wall.Box);
            if (collision is not { } hit
                || (earliest is { } current && hit.Time >= current.Time))
            {
                continue;
            }

            earliest = hit with
            {
                Normal = hit.Time == 0
                    ? hit.Normal
                    : OrientNormal(hit.Normal, moving, wall.Box, delta, hit.Time)
            };
        }

        return earliest;
    }

    private static Collision? Sweep(Scene3DBox moving, Vector3D delta, Scene3DBox obstacle)
    {
        var axes = GetAxes(moving)
            .Concat(GetAxes(obstacle))
            .Append(new Vector3D(0, 1, 0))
            .ToList();
        var relative_start = new Vector3D(
            moving.CenterX - obstacle.CenterX,
            moving.CenterY - obstacle.CenterY,
            moving.CenterZ - obstacle.CenterZ);
        var starts_overlapping = true;
        var initial_collision = (Collision?)null;
        var minimum_penetration = double.PositiveInfinity;
        foreach (var axis in axes)
        {
            var limit = ProjectionRadius(moving, axis)
                + ProjectionRadius(obstacle, axis)
                + surface_clearance_centimeters;
            var distance = Vector3D.DotProduct(relative_start, axis);
            var penetration = limit - Math.Abs(distance);
            if (penetration <= 0)
            {
                starts_overlapping = false;
                break;
            }

            var speed = Vector3D.DotProduct(delta, axis);
            var normal = Math.Abs(distance) < minimum_motion_centimeters
                ? speed > 0 ? -axis : axis
                : distance < 0 ? -axis : axis;
            if (Vector3D.DotProduct(delta, normal) < -minimum_motion_centimeters
                && penetration < minimum_penetration)
            {
                initial_collision = new Collision(0, normal);
                minimum_penetration = penetration;
            }
        }

        if (starts_overlapping)
        {
            return initial_collision;
        }

        var enter = double.NegativeInfinity;
        var exit = double.PositiveInfinity;
        var entering_axis = default(Vector3D);

        foreach (var axis in axes)
        {
            var limit = ProjectionRadius(moving, axis)
                + ProjectionRadius(obstacle, axis)
                + surface_clearance_centimeters;
            var distance = Vector3D.DotProduct(relative_start, axis);
            var speed = Vector3D.DotProduct(delta, axis);
            if (Math.Abs(speed) < minimum_motion_centimeters)
            {
                if (Math.Abs(distance) > limit)
                {
                    return null;
                }

                continue;
            }

            var first = (-limit - distance) / speed;
            var last = (limit - distance) / speed;
            if (first > last)
            {
                (first, last) = (last, first);
            }

            if (first > enter)
            {
                enter = first;
                entering_axis = axis;
            }

            exit = Math.Min(exit, last);
            if (enter > exit)
            {
                return null;
            }
        }

        if (enter < 0 || enter > 1 || exit < 0 || entering_axis.LengthSquared < 0.5)
        {
            return null;
        }

        return new Collision(enter, entering_axis);
    }

    private static Vector3D OrientNormal(
        Vector3D axis,
        Scene3DBox moving,
        Scene3DBox obstacle,
        Vector3D delta,
        double time)
    {
        var relative = new Vector3D(
            moving.CenterX - obstacle.CenterX + (delta.X * time),
            moving.CenterY - obstacle.CenterY + (delta.Y * time),
            moving.CenterZ - obstacle.CenterZ + (delta.Z * time));
        return Vector3D.DotProduct(relative, axis) < 0 ? -axis : axis;
    }

    private static bool Overlaps(Scene3DBox first, Scene3DBox second)
    {
        var offset = new Vector3D(
            first.CenterX - second.CenterX,
            first.CenterY - second.CenterY,
            first.CenterZ - second.CenterZ);
        return GetAxes(first)
            .Concat(GetAxes(second))
            .Append(new Vector3D(0, 1, 0))
            .All(axis =>
                Math.Abs(Vector3D.DotProduct(offset, axis))
                < ProjectionRadius(first, axis) + ProjectionRadius(second, axis));
    }

    private static bool OverlapsVertically(Scene3DBox first, Scene3DBox second) =>
        Math.Abs(first.CenterY - second.CenterY)
        < (first.Height / 2) + (second.Height / 2);

    private static IEnumerable<Vector3D> GetAxes(Scene3DBox box)
    {
        var radians = box.RotationYDegrees * Math.PI / 180;
        var cosine = Math.Cos(radians);
        var sine = Math.Sin(radians);
        yield return new Vector3D(cosine, 0, -sine);
        yield return new Vector3D(sine, 0, cosine);
    }

    private static double ProjectionRadius(Scene3DBox box, Vector3D axis)
    {
        var radians = box.RotationYDegrees * Math.PI / 180;
        var cosine = Math.Cos(radians);
        var sine = Math.Sin(radians);
        var x_axis = new Vector3D(cosine, 0, -sine);
        var z_axis = new Vector3D(sine, 0, cosine);
        return (box.Width / 2 * Math.Abs(Vector3D.DotProduct(axis, x_axis)))
            + (box.Depth / 2 * Math.Abs(Vector3D.DotProduct(axis, z_axis)))
            + (box.Height / 2 * Math.Abs(axis.Y));
    }

    private static Vector3D WallNormal(Scene3DWallBox wall)
    {
        var outward = new Vector3D(wall.OutwardX, 0, wall.OutwardZ);
        if (outward.LengthSquared > 0.0001)
        {
            outward.Normalize();
            return outward;
        }

        var radians = wall.Box.RotationYDegrees * Math.PI / 180;
        return new Vector3D(Math.Sin(radians), 0, Math.Cos(radians));
    }

    private static Scene3DBox Translate(Scene3DBox box, Vector3D delta) =>
        box with
        {
            CenterX = box.CenterX + delta.X,
            CenterY = box.CenterY + delta.Y,
            CenterZ = box.CenterZ + delta.Z
        };

    private readonly record struct Collision(double Time, Vector3D Normal);
}
