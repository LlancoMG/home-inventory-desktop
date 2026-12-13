using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Convierte las paredes y puertas guardadas de un espacio en cajas 3D. Cada
/// puerta abre un hueco y dibuja una hoja de madera para que se distinga a
/// simple vista. Las paredes giran con el espacio igual que el piso.
/// Ya no se dibujan paredes de referencia: si el espacio no tiene paredes
/// guardadas, la escena muestra solo el piso y sus cajas. Además de la caja,
/// cada pared conserva la normal exterior que usa el corte automático de la
/// vista 3D.
/// Las cajas se solapan ligeramente entre sí y con el piso para que ninguna
/// cara quede coplanar: las superficies coplanares producen parpadeo al girar
/// la cámara. Cada pared dibuja sus tramos y dinteles alrededor de las puertas
/// y aberturas; la hoja de la puerta y el hueco se ocultan junto con su pared.
/// </summary>
public static class Scene3DWallPlanner
{
    public const double minimum_wall_height_centimeters = 80;

    /// <summary>Altura mínima de una pared baja, para que se siga viendo el contorno.</summary>
    public const double minimum_low_wall_height_centimeters = 25;

    public const string wall_color = "#8A94A3";

    public const string door_color = "#C08A52";
    private const double shared_wall_tolerance_centimeters = 0.5;

    /// <summary>
    /// Solape vertical y horizontal entre piezas contiguas. Es mayor que la
    /// precisión del búfer de profundidad a las distancias habituales de la
    /// escena y evita que dos caras coplanares se alternen al dibujarse.
    /// </summary>
    public const double surface_overlap_centimeters = 0.5;

    /// <summary>
    /// Separación mínima a cada lado de la pared para decidir cuál es el
    /// exterior de la figura. Se suma medio grosor para quedar fuera de la caja.
    /// </summary>
    private const double normal_sample_margin_centimeters = 0.5;

    /// <summary>
    /// Paredes y puertas de un espacio en sus coordenadas locales. Las puertas
    /// se dibujan como una hoja más gruesa que la pared para que sobresalga y
    /// se vea incluso cuando la habitación es una caja sólida.
    /// </summary>
    public static IReadOnlyList<Scene3DBox> Build(
        SpaceLayoutItemDto viewed,
        IReadOnlyList<SpaceWallDto> walls) =>
        BuildDetailed(viewed, walls)
            .Where(wall => !wall.IsOpening)
            .Select(wall => wall.Box)
            .ToList();

    /// <summary>
    /// Igual que <see cref="Build"/>, pero conserva la normal exterior de cada
    /// tramo para que la vista pueda ocultar las paredes que quedan delante de
    /// la cámara sin esconder las del fondo.
    /// </summary>
    public static IReadOnlyList<Scene3DWallBox> BuildDetailed(
        SpaceLayoutItemDto viewed,
        IReadOnlyList<SpaceWallDto> walls,
        string? group_color = null,
        double height_factor = 1)
    {
        if (walls.Count == 0)
        {
            return [];
        }

        var width = SanitizeSide(viewed.Width);
        var depth = SanitizeSide(viewed.Depth);
        var rotation = Scene3DSceneBuilder.NormalizeRotation(viewed.RotationYDegrees);
        var floor_center_x = width / 2;
        var floor_center_z = depth / 2;
        var boxes = new List<Scene3DWallBox>();

        foreach (var wall in walls)
        {
            var length = (double)SpaceOpeningGeometry.Length(wall);

            if (length <= 0)
            {
                continue;
            }

            var direction_x = (double)(wall.EndX - wall.StartX) / length;
            var direction_z = (double)(wall.EndZ - wall.StartZ) / length;
            var angle = Math.Atan2(direction_z, direction_x) * 180 / Math.PI;
            // Paredes bajas tipo «casa de muñecas» (T-12.12): se escalan sin
            // tocar los datos guardados; las puertas se recortan a la nueva altura.
            var height = height_factor >= 1
                ? Math.Max(minimum_wall_height_centimeters, (double)wall.Height)
                : Math.Max(minimum_low_wall_height_centimeters, (double)wall.Height * height_factor);
            var thickness = Math.Max(0.5, (double)wall.Thickness);
            var wall_rotation = Scene3DSceneBuilder.NormalizeRotation(
                (decimal)(rotation - angle));
            var (outward_x, outward_z) = CalculateOutwardNormal(
                viewed,
                wall,
                width,
                depth,
                rotation);

            // Todas las paredes dibujan sus tramos y dinteles alrededor de los
            // huecos. Antes una pared de borde con puerta se dibujaba solo como
            // hoja porque la puerta no se ocultaba con la cámara; ahora la hoja
            // sigue a su pared y el tramo completo se ve igual que en un plano.
            var first_piece_index = boxes.Count;
            // El fondo de la pared queda embebido en el piso para que su
            // cara inferior no sea coplanar con la cara superior del piso.
            var solid_bottom = -surface_overlap_centimeters;
            var solid_height = height - solid_bottom;
            var solid_center_y = (height + solid_bottom) / 2;
            foreach (var (segment_start, segment_end) in SpaceOpeningGeometry.GetSolidSegments(wall))
            {
                var segment_length = (double)(segment_end - segment_start);
                if (segment_length <= 0.01)
                {
                    continue;
                }

                boxes.Add(CreateWallSegment(
                    (double)wall.StartX,
                    (double)wall.StartZ,
                    direction_x,
                    direction_z,
                    (double)segment_start,
                    segment_length,
                    thickness,
                    solid_height,
                    solid_center_y,
                    rotation,
                    wall_rotation,
                    floor_center_x,
                    floor_center_z,
                    group_color ?? wall_color,
                    viewed.Id,
                    outward_x,
                    outward_z,
                    is_door: false));
            }

            foreach (var door in wall.Doors)
            {
                var door_height = Math.Min((double)door.Height, height);
                if (door_height <= 0.01 || door.Width <= 0)
                {
                    continue;
                }

                if (door.IsOpening)
                {
                    boxes.Add(CreateWallSegment(
                        (double)wall.StartX,
                        (double)wall.StartZ,
                        direction_x,
                        direction_z,
                        (double)door.OffsetCentimeters,
                        (double)door.Width,
                        thickness,
                        door_height,
                        door_height / 2,
                        rotation,
                        wall_rotation,
                        floor_center_x,
                        floor_center_z,
                        group_color ?? wall_color,
                        viewed.Id,
                        outward_x,
                        outward_z,
                        is_door: false,
                        is_opening: true));
                }

                var lintel_height = height - door_height;
                if (lintel_height > 0.01)
                {
                    // El dintel baja hasta dentro de la hoja para que su
                    // cara inferior no coincida con la cara superior.
                    var lintel_bottom = door_height - surface_overlap_centimeters;
                    var lintel_solid_height = height - lintel_bottom;
                    boxes.Add(CreateWallSegment(
                        (double)wall.StartX,
                        (double)wall.StartZ,
                        direction_x,
                        direction_z,
                        (double)door.OffsetCentimeters,
                        (double)door.Width,
                        thickness,
                        lintel_solid_height,
                        (height + lintel_bottom) / 2,
                        rotation,
                        wall_rotation,
                        floor_center_x,
                        floor_center_z,
                        group_color ?? wall_color,
                        viewed.Id,
                        outward_x,
                        outward_z,
                        is_door: false));
                }

                if (door.IsOpening)
                {
                    continue;
                }

                // La hoja se prolonga hacia el piso, el dintel y los tramos
                // laterales. Así queda por delante de la pared, se ve desde
                // ambos lados y no comparte caras exactas con ellas.
                var leaf_bottom = -surface_overlap_centimeters;
                var leaf_top = door_height + surface_overlap_centimeters;
                boxes.Add(CreateWallSegment(
                    (double)wall.StartX,
                    (double)wall.StartZ,
                    direction_x,
                    direction_z,
                    (double)door.OffsetCentimeters - surface_overlap_centimeters,
                    (double)door.Width + (surface_overlap_centimeters * 2),
                    thickness + 4,
                    leaf_top - leaf_bottom,
                    (leaf_top + leaf_bottom) / 2,
                    rotation,
                    wall_rotation,
                    floor_center_x,
                    floor_center_z,
                    door_color,
                    viewed.Id,
                    outward_x,
                    outward_z,
                    is_door: true));
            }

            // Todos los tramos, dinteles, puertas y aberturas de la pared
            // comparten sus extremos para que el corte los trate como una sola.
            var (span_start_x, span_start_z) = RotateAroundFloor(
                (double)wall.StartX,
                (double)wall.StartZ,
                floor_center_x,
                floor_center_z,
                rotation);
            var (span_end_x, span_end_z) = RotateAroundFloor(
                (double)wall.EndX,
                (double)wall.EndZ,
                floor_center_x,
                floor_center_z,
                rotation);
            for (var index = first_piece_index; index < boxes.Count; index++)
            {
                boxes[index] = boxes[index] with
                {
                    SpanStartX = span_start_x,
                    SpanStartZ = span_start_z,
                    SpanEndX = span_end_x,
                    SpanEndZ = span_end_z
                };
            }
        }

        return boxes;
    }

    /// <summary>
    /// Paredes y puertas de todas las habitaciones del nivel visto, en las
    /// coordenadas de la escena. Se incluyen las habitaciones hijas para que
    /// las puertas colocadas en sus bordes también se vean en 3D.
    /// </summary>
    public static IReadOnlyList<Scene3DBox> BuildForScene(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id) =>
        BuildForSceneDetailed(layout, viewed_space_id)
            .Where(wall => !wall.IsOpening)
            .Select(wall => wall.Box)
            .ToList();

    /// <summary>
    /// Igual que <see cref="BuildForScene"/>, pero conserva la normal exterior
    /// de cada pared ya trasladada a las coordenadas de la escena.
    /// </summary>
    public static IReadOnlyList<Scene3DWallBox> BuildForSceneDetailed(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        double height_factor = 1)
    {
        if (layout.Count == 0)
        {
            return [];
        }

        var spaces_by_id = new Dictionary<Guid, SpaceLayoutItemDto>(layout.Count);
        foreach (var item in layout)
        {
            spaces_by_id[item.Id] = item;
        }

        if (!spaces_by_id.TryGetValue(viewed_space_id, out var viewed))
        {
            return [];
        }

        var mirrored_openings = FindAdjacentOpenings(layout, viewed_space_id, spaces_by_id);
        var boxes = new List<Scene3DWallBox>();
        foreach (var item in layout)
        {
            if (item.Walls.Count == 0 || !BelongsToLevel(item, viewed_space_id, spaces_by_id))
            {
                continue;
            }

            var offset_x = (double)(item.AbsoluteX - viewed.AbsoluteX);
            var offset_y = (double)(item.AbsoluteY - viewed.AbsoluteY);
            var offset_z = (double)(item.AbsoluteZ - viewed.AbsoluteZ);
            var walls = item.Walls
                .Select((wall, index) =>
                    mirrored_openings.TryGetValue((item.Id, index), out var openings)
                        ? wall with { Doors = wall.Doors.Concat(openings).ToList() }
                        : wall)
                .ToList();
            foreach (var wall in BuildDetailed(item, walls, item.Color, height_factor))
            {
                boxes.Add(wall with
                {
                    Box = wall.Box with
                    {
                        CenterX = wall.Box.CenterX + offset_x,
                        CenterY = wall.Box.CenterY + offset_y,
                        CenterZ = wall.Box.CenterZ + offset_z
                    },
                    SpanStartX = wall.SpanStartX + offset_x,
                    SpanStartZ = wall.SpanStartZ + offset_z,
                    SpanEndX = wall.SpanEndX + offset_x,
                    SpanEndZ = wall.SpanEndZ + offset_z
                });
            }
        }

        return boxes;
    }

    private static Dictionary<(Guid SpaceId, int WallIndex), List<SpaceDoorDto>> FindAdjacentOpenings(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id,
        IReadOnlyDictionary<Guid, SpaceLayoutItemDto> spaces_by_id)
    {
        var rooms = layout
            .Where(item => item.Type == SpaceType.Room
                && BelongsToLevel(item, viewed_space_id, spaces_by_id))
            .ToList();
        var mirrored = new Dictionary<(Guid SpaceId, int WallIndex), List<SpaceDoorDto>>();

        foreach (var source_room in rooms)
        {
            for (var source_index = 0; source_index < source_room.Walls.Count; source_index++)
            {
                var source_wall = source_room.Walls[source_index];
                // Puertas y aberturas abren el mismo hueco en la pared vecina que
                // comparte el tramo; sin esto la puerta solo se veía desde la
                // habitación que la tiene (T-12.11). La hoja la dibuja su habitación.
                foreach (var opening in source_wall.Doors)
                {
                    var source_start = SpaceOpeningGeometry.PointAt(
                        source_wall,
                        opening.OffsetCentimeters);
                    var source_end = SpaceOpeningGeometry.PointAt(
                        source_wall,
                        opening.OffsetCentimeters + opening.Width);
                    var world_start = ToWorldPoint(source_room, source_start.X, source_start.Z);
                    var world_end = ToWorldPoint(source_room, source_end.X, source_end.Z);

                    foreach (var target_room in rooms.Where(room => room.Id != source_room.Id))
                    {
                        for (var target_index = 0; target_index < target_room.Walls.Count; target_index++)
                        {
                            if (!TryMapOpening(
                                    target_room,
                                    target_room.Walls[target_index],
                                    world_start,
                                    world_end,
                                    out var target_offset,
                                    out var target_width))
                            {
                                continue;
                            }

                            var key = (target_room.Id, target_index);
                            if (!mirrored.TryGetValue(key, out var openings))
                            {
                                openings = [];
                                mirrored.Add(key, openings);
                            }

                            if (target_room.Walls[target_index].Doors.Concat(openings).Any(existing =>
                                Math.Abs(existing.OffsetCentimeters - target_offset)
                                    <= (decimal)shared_wall_tolerance_centimeters
                                && Math.Abs(existing.Width - target_width)
                                    <= (decimal)shared_wall_tolerance_centimeters))
                            {
                                continue;
                            }

                            openings.Add(new SpaceDoorDto(
                                Guid.Empty,
                                target_offset,
                                target_width,
                                opening.Height,
                                IsOpening: true));
                        }
                    }
                }
            }
        }

        return mirrored;
    }

    private static bool TryMapOpening(
        SpaceLayoutItemDto target_room,
        SpaceWallDto target_wall,
        (double X, double Z) world_start,
        (double X, double Z) world_end,
        out decimal offset,
        out decimal width)
    {
        var target_start = ToWorldPoint(
            target_room,
            target_wall.StartX,
            target_wall.StartZ);
        var target_end = ToWorldPoint(
            target_room,
            target_wall.EndX,
            target_wall.EndZ);
        var direction_x = target_end.X - target_start.X;
        var direction_z = target_end.Z - target_start.Z;
        var length = Math.Sqrt((direction_x * direction_x) + (direction_z * direction_z));
        if (length <= 0.01)
        {
            offset = 0;
            width = 0;
            return false;
        }

        direction_x /= length;
        direction_z /= length;
        var start_delta_x = world_start.X - target_start.X;
        var start_delta_z = world_start.Z - target_start.Z;
        var end_delta_x = world_end.X - target_start.X;
        var end_delta_z = world_end.Z - target_start.Z;
        var start_distance = Math.Abs((start_delta_x * direction_z) - (start_delta_z * direction_x));
        var end_distance = Math.Abs((end_delta_x * direction_z) - (end_delta_z * direction_x));
        var start_projection = (start_delta_x * direction_x) + (start_delta_z * direction_z);
        var end_projection = (end_delta_x * direction_x) + (end_delta_z * direction_z);
        var lower = Math.Min(start_projection, end_projection);
        var upper = Math.Max(start_projection, end_projection);

        if (start_distance > shared_wall_tolerance_centimeters
            || end_distance > shared_wall_tolerance_centimeters
            || lower < -shared_wall_tolerance_centimeters
            || upper > length + shared_wall_tolerance_centimeters)
        {
            offset = 0;
            width = 0;
            return false;
        }

        offset = Math.Round((decimal)Math.Clamp(lower, 0, length), 1);
        width = Math.Round((decimal)(upper - lower), 1);
        return width > 0;
    }

    private static (double X, double Z) ToWorldPoint(
        SpaceLayoutItemDto room,
        decimal local_x,
        decimal local_z)
    {
        var center_x = (double)room.Width / 2;
        var center_z = (double)room.Depth / 2;
        var delta_x = (double)local_x - center_x;
        var delta_z = (double)local_z - center_z;
        var radians = (double)room.RotationYDegrees * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        return (
            (double)room.AbsoluteX + center_x + (delta_x * cos) + (delta_z * sin),
            (double)room.AbsoluteZ + center_z - (delta_x * sin) + (delta_z * cos));
    }

    private static bool BelongsToLevel(
        SpaceLayoutItemDto space,
        Guid viewed_space_id,
        IReadOnlyDictionary<Guid, SpaceLayoutItemDto> spaces_by_id)
    {
        var visited = new HashSet<Guid>();
        var cursor = space;

        while (true)
        {
            if (cursor.Id == viewed_space_id)
            {
                return true;
            }

            if (cursor.ParentId is not Guid parent_id
                || !visited.Add(cursor.Id)
                || !spaces_by_id.TryGetValue(parent_id, out cursor))
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Normal horizontal que apunta hacia afuera de la habitación. Se toman
    /// dos muestras a cada lado de la pared y se comprueba cuál queda fuera de
    /// la figura del espacio; así funciona con rectángulos, óvalos y polígonos,
    /// incluso cóncavos, sin depender del centro del piso. Una pared interior
    /// (con la habitación a ambos lados) o sin exterior claro devuelve (0, 0)
    /// y queda siempre visible. La normal se gira junto con el espacio.
    /// </summary>
    private static (double X, double Z) CalculateOutwardNormal(
        SpaceLayoutItemDto viewed,
        SpaceWallDto wall,
        double width,
        double depth,
        double rotation_degrees)
    {
        var direction_x = (double)(wall.EndX - wall.StartX);
        var direction_z = (double)(wall.EndZ - wall.StartZ);
        var length = Math.Sqrt((direction_x * direction_x) + (direction_z * direction_z));
        if (length <= 0)
        {
            return (0, 0);
        }

        direction_x /= length;
        direction_z /= length;
        var normal_x = direction_z;
        var normal_z = -direction_x;

        var midpoint_x = (double)(wall.StartX + wall.EndX) / 2;
        var midpoint_z = (double)(wall.StartZ + wall.EndZ) / 2;
        var sample_distance = Math.Max(
            normal_sample_margin_centimeters,
            ((double)wall.Thickness / 2) + normal_sample_margin_centimeters);
        var plus_inside = SpaceShapeGeometry.IsInside(
            viewed.ShapeKind,
            viewed.ShapePoints,
            width,
            depth,
            midpoint_x + (normal_x * sample_distance),
            midpoint_z + (normal_z * sample_distance));
        var minus_inside = SpaceShapeGeometry.IsInside(
            viewed.ShapeKind,
            viewed.ShapePoints,
            width,
            depth,
            midpoint_x - (normal_x * sample_distance),
            midpoint_z - (normal_z * sample_distance));

        // Si los dos lados están dentro (pared interior) o los dos fuera, no
        // hay un exterior claro: la pared se deja visible.
        if (plus_inside == minus_inside)
        {
            return (0, 0);
        }

        if (plus_inside)
        {
            normal_x = -normal_x;
            normal_z = -normal_z;
        }

        return RotateVector(normal_x, normal_z, rotation_degrees);
    }

    private static (double X, double Z) RotateVector(
        double x,
        double z,
        double rotation_degrees)
    {
        if (rotation_degrees == 0)
        {
            return (x, z);
        }

        var radians = rotation_degrees * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        return ((x * cos) + (z * sin), (-x * sin) + (z * cos));
    }

    private static Scene3DWallBox CreateWallSegment(
        double start_x,
        double start_z,
        double direction_x,
        double direction_z,
        double offset,
        double length,
        double thickness,
        double height,
        double center_y,
        double floor_rotation,
        double wall_rotation,
        double floor_center_x,
        double floor_center_z,
        string color,
        Guid space_id,
        double outward_x,
        double outward_z,
        bool is_door,
        bool is_opening = false)
    {
        var local_x = start_x + (direction_x * (offset + (length / 2)));
        var local_z = start_z + (direction_z * (offset + (length / 2)));
        var (center_x, center_z) = RotateAroundFloor(
            local_x,
            local_z,
            floor_center_x,
            floor_center_z,
            floor_rotation);

        var box = new Scene3DBox(
            Guid.Empty,
            string.Empty,
            center_x,
            center_y,
            center_z,
            length,
            height,
            thickness,
            wall_rotation,
            color);
        return new Scene3DWallBox(
            box,
            space_id,
            outward_x,
            outward_z,
            is_door,
            is_opening);
    }

    private static (double X, double Z) RotateAroundFloor(
        double x,
        double z,
        double center_x,
        double center_z,
        double rotation_degrees)
    {
        if (rotation_degrees == 0)
        {
            return (x, z);
        }

        var radians = rotation_degrees * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var dx = x - center_x;
        var dz = z - center_z;
        return (
            center_x + (dx * cos) + (dz * sin),
            center_z - (dx * sin) + (dz * cos));
    }

    private static double SanitizeSide(decimal side) =>
        side < (decimal)Scene3DSceneBuilder.minimum_side_centimeters
            ? Scene3DSceneBuilder.minimum_side_centimeters
            : (double)side;
}
