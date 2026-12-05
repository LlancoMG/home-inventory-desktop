using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

public sealed record PlanWallOpeningEndpoint(
    PlanDoorRoom Room,
    int WallIndex,
    decimal Offset,
    double PixelX,
    double PixelY);

public sealed record PlanWallOpeningPlacement(
    bool IsValid,
    Guid? RoomId,
    string Hint,
    PlanDoorTarget? Target,
    PlanDoorPreview Preview);

/// <summary>
/// Ajusta los dos extremos de una abertura a una misma pared persistida y
/// calcula el hueco con la escala local de la habitación.
/// </summary>
public static class PlanWallOpeningPlacementCalculator
{
    public const double snap_pixels = PlanDoorPlacementCalculator.snap_pixels;
    private const double minimum_snap_centimeters = 8;
    private const double maximum_snap_centimeters = 40;
    private const decimal coordinate_tolerance_centimeters = 0.5m;

    public static PlanWallOpeningEndpoint? ResolveEndpoint(
        double pointer_x_pixels,
        double pointer_y_pixels,
        IReadOnlyList<PlanDoorRoom> rooms,
        double scale,
        double origin_x,
        double origin_y)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        ValidateScale(scale);

        var (world_x, world_z) = ToWorld(
            pointer_x_pixels,
            pointer_y_pixels,
            scale,
            origin_x,
            origin_y);
        var snap_tolerance = GetSnapTolerance(scale);
        PlanWallOpeningEndpoint? best_endpoint = null;
        var best_distance = double.MaxValue;

        foreach (var room in rooms)
        {
            var (local_x, local_z) = ToLocal(room, world_x, world_z);
            for (var wall_index = 0; wall_index < room.Walls.Count; wall_index++)
            {
                var wall = room.Walls[wall_index];
                var length = (double)SpaceOpeningGeometry.Length(wall);
                if (length <= 0)
                {
                    continue;
                }

                var projection = Project(
                    local_x,
                    local_z,
                    wall.StartX,
                    wall.StartZ,
                    wall.EndX,
                    wall.EndZ,
                    length);
                if (projection.Distance > snap_tolerance || projection.Distance >= best_distance)
                {
                    continue;
                }

                var offset = RoundOffset((decimal)projection.Offset);
                var point = SpaceOpeningGeometry.PointAt(wall, offset);
                var pixel = ToPixels(room, (double)point.X, (double)point.Z, scale, origin_x, origin_y);
                best_distance = projection.Distance;
                best_endpoint = new PlanWallOpeningEndpoint(
                    room,
                    wall_index,
                    offset,
                    pixel.X,
                    pixel.Y);
            }
        }

        return best_endpoint;
    }

    public static PlanWallOpeningPlacement Calculate(
        PlanWallOpeningEndpoint start,
        double pointer_x_pixels,
        double pointer_y_pixels,
        double scale,
        double origin_x,
        double origin_y)
    {
        ArgumentNullException.ThrowIfNull(start);
        ValidateScale(scale);

        if (start.WallIndex < 0 || start.WallIndex >= start.Room.Walls.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(start), "La pared de inicio ya no existe.");
        }

        var wall = start.Room.Walls[start.WallIndex];
        var (world_x, world_z) = ToWorld(
            pointer_x_pixels,
            pointer_y_pixels,
            scale,
            origin_x,
            origin_y);
        var (local_x, local_z) = ToLocal(start.Room, world_x, world_z);
        var length = SpaceOpeningGeometry.Length(wall);
        var projection = Project(
            local_x,
            local_z,
            wall.StartX,
            wall.StartZ,
            wall.EndX,
            wall.EndZ,
            (double)length);
        var end_offset = RoundOffset((decimal)projection.Offset);
        var end_point = SpaceOpeningGeometry.PointAt(wall, end_offset);
        var end_pixel = ToPixels(
            start.Room,
            (double)end_point.X,
            (double)end_point.Z,
            scale,
            origin_x,
            origin_y);
        var preview = new PlanDoorPreview(
            start.PixelX,
            start.PixelY,
            end_pixel.X,
            end_pixel.Y,
            IsValid: false);

        if (projection.Distance > GetSnapTolerance(scale))
        {
            return Invalid(start.Room.SpaceId, "El segundo clic debe caer sobre la misma pared.", preview);
        }

        var door_width = Math.Abs(end_offset - start.Offset);
        if (door_width < SpaceOpeningRules.minimum_door_width_centimeters
            || door_width > SpaceOpeningRules.maximum_door_width_centimeters)
        {
            return Invalid(
                start.Room.SpaceId,
                $"La abertura debe medir entre {SpaceOpeningRules.minimum_door_width_centimeters} y {SpaceOpeningRules.maximum_door_width_centimeters} cm.",
                preview);
        }

        var door_offset = Math.Min(start.Offset, end_offset);
        if (wall.Doors.Any(door =>
            door_offset < door.OffsetCentimeters + door.Width - coordinate_tolerance_centimeters
            && door_offset + door_width > door.OffsetCentimeters + coordinate_tolerance_centimeters))
        {
            return Invalid(start.Room.SpaceId, "La abertura se superpone con otra puerta o abertura.", preview);
        }

        var target = new PlanDoorTarget(
            start.Room,
            start.WallIndex,
            wall.StartX,
            wall.StartZ,
            wall.EndX,
            wall.EndZ,
            wall.Thickness,
            wall.Height,
            door_offset,
            door_width,
            Math.Min(PlanDoorPlacementCalculator.default_door_height_centimeters, wall.Height));

        return new PlanWallOpeningPlacement(
            true,
            start.Room.SpaceId,
            $"Abertura de {door_width:0.#} × {target.DoorHeight:0.#} cm en «{start.Room.Name}». Haz clic para crearla.",
            target,
            preview with { IsValid = true });
    }

    private static PlanWallOpeningPlacement Invalid(
        Guid room_id,
        string hint,
        PlanDoorPreview preview) =>
        new(false, room_id, hint, null, preview with { IsValid = false });

    private static (double Offset, double Distance) Project(
        double x,
        double z,
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z,
        double length)
    {
        var direction_x = ((double)end_x - (double)start_x) / length;
        var direction_z = ((double)end_z - (double)start_z) / length;
        var offset = Math.Clamp(
            (((x - (double)start_x) * direction_x)
                + ((z - (double)start_z) * direction_z)),
            0,
            length);
        var nearest_x = (double)start_x + (direction_x * offset);
        var nearest_z = (double)start_z + (direction_z * offset);
        var delta_x = x - nearest_x;
        var delta_z = z - nearest_z;
        return (offset, Math.Sqrt((delta_x * delta_x) + (delta_z * delta_z)));
    }

    private static decimal RoundOffset(decimal offset) => Math.Round(offset, 1);

    private static double GetSnapTolerance(double scale) =>
        Math.Clamp(snap_pixels / scale, minimum_snap_centimeters, maximum_snap_centimeters);

    private static void ValidateScale(double scale)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }
    }

    private static (double X, double Z) ToWorld(
        double pixel_x,
        double pixel_y,
        double scale,
        double origin_x,
        double origin_y) =>
        ((pixel_x - origin_x) / scale, (pixel_y - origin_y) / scale);

    private static (double X, double Z) ToLocal(PlanDoorRoom room, double world_x, double world_z)
    {
        var radians = (double)room.RotationYDegrees * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var center_x = (double)room.PositionX + ((double)room.Width / 2);
        var center_z = (double)room.PositionZ + ((double)room.Depth / 2);
        var delta_x = world_x - center_x;
        var delta_z = world_z - center_z;
        return (
            (delta_x * cos) + (delta_z * sin) + ((double)room.Width / 2),
            (-delta_x * sin) + (delta_z * cos) + ((double)room.Depth / 2));
    }

    private static (double X, double Y) ToPixels(
        PlanDoorRoom room,
        double local_x,
        double local_z,
        double scale,
        double origin_x,
        double origin_y)
    {
        var radians = (double)room.RotationYDegrees * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var center_x = (double)room.PositionX + ((double)room.Width / 2);
        var center_z = (double)room.PositionZ + ((double)room.Depth / 2);
        var delta_x = local_x - ((double)room.Width / 2);
        var delta_z = local_z - ((double)room.Depth / 2);
        var world_x = center_x + (delta_x * cos) - (delta_z * sin);
        var world_z = center_z + (delta_x * sin) + (delta_z * cos);
        return (origin_x + (world_x * scale), origin_y + (world_z * scale));
    }
}
