using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>Habitación candidata para colocar una puerta en el plano.</summary>
public sealed record PlanDoorRoom(
    Guid SpaceId,
    string Name,
    SpaceType Type,
    decimal PositionX,
    decimal PositionZ,
    decimal Width,
    decimal Depth,
    decimal RotationYDegrees,
    SpaceShapeKind ShapeKind,
    string ShapePoints,
    IReadOnlyList<SpaceWallDto> Walls);

/// <summary>Pared y hueco que se crearán al confirmar la puerta.</summary>
public sealed record PlanDoorTarget(
    PlanDoorRoom Room,
    int ExistingWallIndex,
    decimal WallStartX,
    decimal WallStartZ,
    decimal WallEndX,
    decimal WallEndZ,
    decimal WallThickness,
    decimal WallHeight,
    decimal DoorOffset,
    decimal DoorWidth,
    decimal DoorHeight);

/// <summary>Puerta existente que se eliminará al confirmar.</summary>
public sealed record PlanDoorRemoval(
    PlanDoorRoom Room,
    int ExistingWallIndex,
    int DoorIndex,
    decimal DoorWidth);

/// <summary>Línea de vista previa en píxeles del lienzo.</summary>
public sealed record PlanDoorPreview(
    double X1,
    double Y1,
    double X2,
    double Y2,
    bool IsValid);

/// <summary>
/// Resultado de apuntar con la herramienta de puertas. Si <see cref="IsValid"/>
/// es verdadero, <see cref="Target"/> contiene la pared y el hueco a guardar, o
/// <see cref="Removal"/> la puerta existente que se eliminará.
/// </summary>
public sealed record PlanDoorPlacement(
    bool IsValid,
    bool IsInsideRoom,
    Guid? RoomId,
    string Hint,
    PlanDoorTarget? Target,
    PlanDoorPreview Preview,
    PlanDoorRemoval? Removal = null);

/// <summary>
/// Calcula dónde cae una puerta sobre el borde de una habitación. Trabaja en
/// centímetros dentro del espacio visto y devuelve la vista previa ya convertida
/// a píxeles; así el dibujo y las pruebas comparten la misma geometría.
/// </summary>
public static class PlanDoorPlacementCalculator
{
    public const decimal default_door_width_centimeters = 80m;
    public const decimal minimum_wall_margin_centimeters = 10m;
    public const decimal default_wall_thickness_centimeters = 8m;
    public const decimal default_wall_height_centimeters = 250m;
    public const decimal default_door_height_centimeters = 210m;
    public const double snap_pixels = 18;
    private const double minimum_snap_centimeters = 8;
    private const double maximum_snap_centimeters = 40;
    private const double match_tolerance_centimeters = 0.5;
    private const int ellipse_segments = 96;

    public static PlanDoorPlacement Calculate(
        double pointer_x_pixels,
        double pointer_y_pixels,
        IReadOnlyList<PlanDoorRoom> rooms,
        double scale,
        double origin_x,
        double origin_y)
    {
        ArgumentNullException.ThrowIfNull(rooms);

        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        var pointer_x = ((pointer_x_pixels - origin_x) / scale);
        var pointer_y = ((pointer_y_pixels - origin_y) / scale);

        var tolerance_centimeters = GetSnapTolerance(scale);
        // Un píxel de margen permite acertar en el borde sin que un clic
        // ligeramente hacia dentro se considere interior.
        var border_tolerance_centimeters = Math.Max(0.01, 1.0 / scale);

        PlanDoorRoom? containing_room = null;
        var containing_closest = default(ClosestPoint);
        var containing_distance = double.MaxValue;

        foreach (var room in rooms)
        {
            var (local_x, local_y) = ToLocal(room, pointer_x, pointer_y);
            var boundary = GetBoundary(room);
            if (boundary.Count == 0 || !IsInside(room, local_x, local_y))
            {
                continue;
            }

            var closest = FindClosest(boundary, local_x, local_y);
            if (closest.Distance < containing_distance)
            {
                containing_distance = closest.Distance;
                containing_room = room;
                containing_closest = closest;
            }
        }

        // Si el puntero está dentro de una habitación, se avisa de que esa
        // zona no es válida; solo el borde (a menos de un píxel) admite la puerta.
        if (containing_room is not null && containing_distance > border_tolerance_centimeters)
        {
            var nearest_pixels = ToWorldPixels(
                containing_room,
                containing_closest.X,
                containing_closest.Z,
                scale,
                origin_x,
                origin_y);
            return Invalid(
                containing_room,
                is_inside: true,
                "Las puertas se colocan en el borde de la habitación, no en su interior.",
                pointer_x_pixels,
                pointer_y_pixels,
                new PlanDoorPreview(
                    pointer_x_pixels,
                    pointer_y_pixels,
                    nearest_pixels.X,
                    nearest_pixels.Y,
                    IsValid: false));
        }

        PlanDoorRoom? best_room = containing_room;
        var best_closest = containing_closest;
        var best_distance = containing_distance;

        if (best_room is null)
        {
            foreach (var room in rooms)
            {
                var (local_x, local_y) = ToLocal(room, pointer_x, pointer_y);
                var boundary = GetBoundary(room);
                if (boundary.Count == 0)
                {
                    continue;
                }

                var closest = FindClosest(boundary, local_x, local_y);
                if (closest.Distance > tolerance_centimeters)
                {
                    continue;
                }

                if (closest.Distance < best_distance)
                {
                    best_distance = closest.Distance;
                    best_room = room;
                    best_closest = closest;
                }
            }
        }

        if (best_room is null)
        {
            return Invalid(
                room: null,
                is_inside: false,
                hint: "Coloca la puerta sobre el borde de una habitación.",
                pointer_x_pixels,
                pointer_y_pixels,
                CreateCrossPreview(pointer_x_pixels, pointer_y_pixels));
        }

        var nearest_on_border_pixels = ToWorldPixels(
            best_room,
            best_closest.X,
            best_closest.Z,
            scale,
            origin_x,
            origin_y);

        if (best_room.ShapeKind == SpaceShapeKind.Ellipse)
        {
            return new PlanDoorPlacement(
                IsValid: false,
                IsInsideRoom: false,
                best_room.SpaceId,
                "Las puertas manuales se admiten en habitaciones rectangulares o poligonales.",
                Target: null,
                new PlanDoorPreview(
                    nearest_on_border_pixels.X,
                    nearest_on_border_pixels.Y,
                    pointer_x_pixels,
                    pointer_y_pixels,
                    IsValid: false));
        }

        return BuildTarget(
            best_room,
            best_closest,
            is_inside: false,
            scale,
            origin_x,
            origin_y);
    }

    private static PlanDoorPlacement BuildTarget(
        PlanDoorRoom room,
        ClosestPoint closest,
        bool is_inside,
        double scale,
        double origin_x,
        double origin_y)
    {
        var edge = closest.Segment;
        var edge_length = edge.Length;
        var margin = (double)minimum_wall_margin_centimeters;
        var available = edge_length - (margin * 2);
        var existing_index = FindMatchingWall(room.Walls, edge);
        var wall = existing_index >= 0 ? room.Walls[existing_index] : null;

        // Apuntar a una puerta existente la marca para eliminarla.
        if (wall is not null)
        {
            var door_index = FindDoorAt(wall, edge, closest.Parameter);
            if (door_index >= 0)
            {
                var door = wall.Doors[door_index];
                var door_start = GetDoorStartOnEdge(wall, edge, door);
                var removal_preview = CreateEdgePreview(
                    room,
                    edge,
                    door_start,
                    (double)door.Width,
                    scale,
                    origin_x,
                    origin_y);
                return new PlanDoorPlacement(
                    IsValid: true,
                    IsInsideRoom: is_inside,
                    room.SpaceId,
                    $"Puerta de {door.Width:0.#} cm en «{room.Name}». Haz clic para eliminarla.",
                    Target: null,
                    removal_preview with { IsValid = true },
                    new PlanDoorRemoval(room, existing_index, door_index, door.Width));
            }
        }

        if (available < (double)SpaceOpeningRules.minimum_door_width_centimeters)
        {
            var nearest_pixels = ToWorldPixels(room, closest.X, closest.Z, scale, origin_x, origin_y);
            return Invalid(
                room,
                is_inside,
                "Este borde es demasiado corto para colocar una puerta.",
                nearest_pixels.X,
                nearest_pixels.Y,
                CreateCrossPreview(nearest_pixels.X, nearest_pixels.Y));
        }

        var door_width = (decimal)Math.Min((double)default_door_width_centimeters, available);
        door_width = Math.Max(SpaceOpeningRules.minimum_door_width_centimeters, Math.Round(door_width, 1));

        var desired_start = closest.Parameter - ((double)door_width / 2);
        var maximum_start = edge_length - (double)door_width - margin;
        if (desired_start < margin || desired_start > maximum_start + 0.001)
        {
            var nearest_pixels = ToWorldPixels(room, closest.X, closest.Z, scale, origin_x, origin_y);
            return Invalid(
                room,
                is_inside,
                "La puerta no cabe en ese tramo; acércate al centro del borde.",
                nearest_pixels.X,
                nearest_pixels.Y,
                CreateCrossPreview(nearest_pixels.X, nearest_pixels.Y));
        }

        var door_offset_on_edge = desired_start;
        var wall_height = wall?.Height ?? default_wall_height_centimeters;
        var door_height = Math.Min(default_door_height_centimeters, wall_height);

        var door_offset = (decimal)Math.Round(door_offset_on_edge, 1);
        if (wall is not null)
        {
            var reversed = IsReversed(wall, edge);
            door_offset = reversed
                ? Math.Round(SpaceOpeningGeometry.Length(wall) - (decimal)door_offset_on_edge - door_width, 1)
                : door_offset;
            door_offset = Math.Max(0, door_offset);

            if (HasOverlappingDoor(wall, edge, (decimal)door_offset_on_edge, door_width))
            {
                var preview = CreateEdgePreview(
                    room,
                    edge,
                    door_offset_on_edge,
                    (double)door_width,
                    scale,
                    origin_x,
                    origin_y);
                return new PlanDoorPlacement(
                    IsValid: false,
                    IsInsideRoom: false,
                    room.SpaceId,
                    "Ya hay una puerta en ese tramo.",
                    Target: null,
                    preview with { IsValid = false });
            }
        }

        var target = new PlanDoorTarget(
            room,
            existing_index,
            wall?.StartX ?? (decimal)edge.X1,
            wall?.StartZ ?? (decimal)edge.Y1,
            wall?.EndX ?? (decimal)edge.X2,
            wall?.EndZ ?? (decimal)edge.Y2,
            wall?.Thickness ?? default_wall_thickness_centimeters,
            wall_height,
            door_offset,
            door_width,
            door_height);

        var valid_preview = CreateEdgePreview(
            room,
            edge,
            door_offset_on_edge,
            (double)door_width,
            scale,
            origin_x,
            origin_y);

        return new PlanDoorPlacement(
            IsValid: true,
            IsInsideRoom: false,
            room.SpaceId,
            $"Puerta de {door_width:0.#} cm en «{room.Name}». Haz clic para colocarla.",
            target,
            valid_preview with { IsValid = true });
    }

    /// <summary>
    /// Devuelve el índice de la puerta cuya franja contiene el punto apuntado
    /// sobre el borde, o -1 si no hay ninguna.
    /// </summary>
    private static int FindDoorAt(
        SpaceWallDto wall,
        BoundarySegment edge,
        double parameter)
    {
        for (var index = 0; index < wall.Doors.Count; index++)
        {
            var door = wall.Doors[index];
            var start = GetDoorStartOnEdge(wall, edge, door);
            if (parameter >= start - match_tolerance_centimeters
                && parameter <= start + (double)door.Width + match_tolerance_centimeters)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Posición del inicio de la puerta medida sobre el borde, teniendo en
    /// cuenta que una pared puede estar guardada en sentido inverso.
    /// </summary>
    private static double GetDoorStartOnEdge(
        SpaceWallDto wall,
        BoundarySegment edge,
        SpaceDoorDto door)
    {
        var length = (double)SpaceOpeningGeometry.Length(wall);
        return IsReversed(wall, edge)
            ? length - (double)door.OffsetCentimeters - (double)door.Width
            : (double)door.OffsetCentimeters;
    }

    private static bool HasOverlappingDoor(
        SpaceWallDto wall,
        BoundarySegment edge,
        decimal door_start,
        decimal door_width)
    {
        var reversed = IsReversed(wall, edge);
        var length = SpaceOpeningGeometry.Length(wall);
        var door_end = door_start + door_width;
        foreach (var door in wall.Doors)
        {
            var existing_start = reversed
                ? length - door.OffsetCentimeters - door.Width
                : door.OffsetCentimeters;
            var existing_end = existing_start + door.Width;
            if (door_start < existing_end - (decimal)match_tolerance_centimeters
                && door_end > existing_start + (decimal)match_tolerance_centimeters)
            {
                return true;
            }
        }

        return false;
    }

    private static int FindMatchingWall(
        IReadOnlyList<SpaceWallDto> walls,
        BoundarySegment edge)
    {
        for (var index = 0; index < walls.Count; index++)
        {
            var wall = walls[index];
            if ((IsNear(wall.StartX, edge.X1)
                    && IsNear(wall.StartZ, edge.Y1)
                    && IsNear(wall.EndX, edge.X2)
                    && IsNear(wall.EndZ, edge.Y2))
                || (IsNear(wall.StartX, edge.X2)
                    && IsNear(wall.StartZ, edge.Y2)
                    && IsNear(wall.EndX, edge.X1)
                    && IsNear(wall.EndZ, edge.Y1)))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsReversed(SpaceWallDto wall, BoundarySegment edge) =>
        IsNear(wall.StartX, edge.X2) && IsNear(wall.StartZ, edge.Y2);

    private static bool IsNear(decimal value, double expected) =>
        Math.Abs((double)value - expected) <= match_tolerance_centimeters;

    private static PlanDoorPlacement Invalid(
        PlanDoorRoom? room,
        bool is_inside,
        string hint,
        double pointer_x_pixels,
        double pointer_y_pixels,
        PlanDoorPreview preview) =>
        new(
            IsValid: false,
            is_inside,
            room?.SpaceId,
            hint,
            Target: null,
            preview with
            {
                X1 = preview.X1,
                Y1 = preview.Y1,
                X2 = preview.X2,
                Y2 = preview.Y2,
                IsValid = false
            });

    private static PlanDoorPreview CreateCrossPreview(double x, double y) =>
        new(x - 6, y, x + 6, y, IsValid: false);

    private static PlanDoorPreview CreateEdgePreview(
        PlanDoorRoom room,
        BoundarySegment edge,
        double door_start,
        double door_width,
        double scale,
        double origin_x,
        double origin_y)
    {
        var direction_x = (edge.X2 - edge.X1) / edge.Length;
        var direction_y = (edge.Y2 - edge.Y1) / edge.Length;
        var start_x = edge.X1 + (direction_x * door_start);
        var start_y = edge.Y1 + (direction_y * door_start);
        var end_x = edge.X1 + (direction_x * (door_start + door_width));
        var end_y = edge.Y1 + (direction_y * (door_start + door_width));
        var start = ToWorldPixels(room, start_x, start_y, scale, origin_x, origin_y);
        var end = ToWorldPixels(room, end_x, end_y, scale, origin_x, origin_y);
        return new PlanDoorPreview(start.X, start.Y, end.X, end.Y, IsValid: true);
    }

    private static double GetSnapTolerance(double scale) =>
        Math.Clamp(snap_pixels / scale, minimum_snap_centimeters, maximum_snap_centimeters);

    private static (double X, double Y) ToLocal(
        PlanDoorRoom room,
        double pointer_x,
        double pointer_y)
    {
        var angle = (double)room.RotationYDegrees * Math.PI / 180;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        var center_x = (double)room.PositionX + ((double)room.Width / 2);
        var center_y = (double)room.PositionZ + ((double)room.Depth / 2);
        var delta_x = pointer_x - center_x;
        var delta_y = pointer_y - center_y;
        return (
            (delta_x * cos) + (delta_y * sin) + ((double)room.Width / 2),
            (-delta_x * sin) + (delta_y * cos) + ((double)room.Depth / 2));
    }

    private static (double X, double Y) ToWorldPixels(
        PlanDoorRoom room,
        double local_x,
        double local_y,
        double scale,
        double origin_x,
        double origin_y)
    {
        var angle = (double)room.RotationYDegrees * Math.PI / 180;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        var center_x = (double)room.PositionX + ((double)room.Width / 2);
        var center_y = (double)room.PositionZ + ((double)room.Depth / 2);
        var delta_x = local_x - ((double)room.Width / 2);
        var delta_y = local_y - ((double)room.Depth / 2);
        var world_x = center_x + (delta_x * cos) - (delta_y * sin);
        var world_y = center_y + (delta_x * sin) + (delta_y * cos);
        return (
            origin_x + (world_x * scale),
            origin_y + (world_y * scale));
    }

    private static IReadOnlyList<BoundarySegment> GetBoundary(PlanDoorRoom room)
    {
        var width = (double)room.Width;
        var depth = (double)room.Depth;
        var segments = new List<BoundarySegment>();

        if (room.ShapeKind == SpaceShapeKind.Polygon)
        {
            var points = SpaceShape.Parse(room.ShapePoints);
            if (points.Count >= SpaceShape.minimum_points)
            {
                for (var index = 0; index < points.Count; index++)
                {
                    var next = (index + 1) % points.Count;
                    segments.Add(new BoundarySegment(
                        (double)points[index].X * width,
                        (double)points[index].Y * depth,
                        (double)points[next].X * width,
                        (double)points[next].Y * depth));
                }

                return RemoveDegenerate(segments);
            }
        }

        if (room.ShapeKind == SpaceShapeKind.Ellipse)
        {
            var center_x = width / 2;
            var center_y = depth / 2;
            var radius_x = width / 2;
            var radius_y = depth / 2;
            for (var index = 0; index < ellipse_segments; index++)
            {
                var angle = (2 * Math.PI * index) / ellipse_segments;
                var next_angle = (2 * Math.PI * (index + 1)) / ellipse_segments;
                segments.Add(new BoundarySegment(
                    center_x + (radius_x * Math.Cos(angle)),
                    center_y + (radius_y * Math.Sin(angle)),
                    center_x + (radius_x * Math.Cos(next_angle)),
                    center_y + (radius_y * Math.Sin(next_angle))));
            }

            return RemoveDegenerate(segments);
        }

        segments.Add(new BoundarySegment(0, 0, width, 0));
        segments.Add(new BoundarySegment(width, 0, width, depth));
        segments.Add(new BoundarySegment(width, depth, 0, depth));
        segments.Add(new BoundarySegment(0, depth, 0, 0));
        return RemoveDegenerate(segments);
    }

    private static IReadOnlyList<BoundarySegment> RemoveDegenerate(
        IReadOnlyList<BoundarySegment> segments) =>
        segments.Where(segment => segment.Length > 0.001).ToList();

    private static ClosestPoint FindClosest(
        IReadOnlyList<BoundarySegment> segments,
        double x,
        double y)
    {
        var best = default(ClosestPoint);
        var best_distance = double.MaxValue;
        foreach (var segment in segments)
        {
            var length = segment.Length;
            var direction_x = (segment.X2 - segment.X1) / length;
            var direction_y = (segment.Y2 - segment.Y1) / length;
            var projected = ((x - segment.X1) * direction_x) + ((y - segment.Y1) * direction_y);
            var parameter = Math.Clamp(projected, 0, length);
            var closest_x = segment.X1 + (direction_x * parameter);
            var closest_y = segment.Y1 + (direction_y * parameter);
            var distance = Math.Sqrt(
                ((closest_x - x) * (closest_x - x))
                + ((closest_y - y) * (closest_y - y)));
            if (distance < best_distance)
            {
                best_distance = distance;
                best = new ClosestPoint(closest_x, closest_y, distance, segment, parameter);
            }
        }

        return best;
    }

    private static bool IsInside(PlanDoorRoom room, double x, double y) =>
        SpaceShapeGeometry.IsInside(
            room.ShapeKind,
            room.ShapePoints,
            (double)room.Width,
            (double)room.Depth,
            x,
            y);

    private readonly record struct BoundarySegment(
        double X1,
        double Y1,
        double X2,
        double Y2)
    {
        public double Length => Math.Sqrt(
            ((X2 - X1) * (X2 - X1)) + ((Y2 - Y1) * (Y2 - Y1)));
    }

    private readonly record struct ClosestPoint(
        double X,
        double Z,
        double Distance,
        BoundarySegment Segment,
        double Parameter);
}
