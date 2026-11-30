using HomeInventory.Application.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Convierte las paredes y puertas guardadas de un espacio en cajas 3D. Cada
/// puerta abre un hueco, deja un dintel y dibuja una hoja de madera para que se
/// distinga a simple vista. Las paredes giran con el espacio igual que el piso.
/// Ya no se dibujan paredes de referencia: si el espacio no tiene paredes
/// guardadas, la escena muestra solo el piso y sus cajas. Además de la caja,
/// cada pared conserva la normal exterior que usa el corte automático de la
/// vista 3D.
/// </summary>
public static class Scene3DWallPlanner
{
    public const double minimum_wall_height_centimeters = 80;

    public const string wall_color = "#8A94A3";

    public const string door_color = "#C08A52";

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
        BuildDetailed(viewed, walls).Select(wall => wall.Box).ToList();

    /// <summary>
    /// Igual que <see cref="Build"/>, pero conserva la normal exterior de cada
    /// tramo para que la vista pueda ocultar las paredes que quedan delante de
    /// la cámara sin esconder las del fondo.
    /// </summary>
    public static IReadOnlyList<Scene3DWallBox> BuildDetailed(
        SpaceLayoutItemDto viewed,
        IReadOnlyList<SpaceWallDto> walls)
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
            var height = Math.Max(minimum_wall_height_centimeters, (double)wall.Height);
            var thickness = Math.Max(0.5, (double)wall.Thickness);
            var wall_rotation = Scene3DSceneBuilder.NormalizeRotation(
                (decimal)(rotation - angle));
            var (outward_x, outward_z) = CalculateOutwardNormal(
                viewed,
                wall,
                width,
                depth,
                rotation);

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
                    height,
                    height / 2,
                    rotation,
                    wall_rotation,
                    floor_center_x,
                    floor_center_z,
                    wall_color,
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

                var lintel_height = height - door_height;
                if (lintel_height > 0.01)
                {
                    boxes.Add(CreateWallSegment(
                        (double)wall.StartX,
                        (double)wall.StartZ,
                        direction_x,
                        direction_z,
                        (double)door.OffsetCentimeters,
                        (double)door.Width,
                        thickness,
                        lintel_height,
                        door_height + (lintel_height / 2),
                        rotation,
                        wall_rotation,
                        floor_center_x,
                        floor_center_z,
                        wall_color,
                        viewed.Id,
                        outward_x,
                        outward_z,
                        is_door: false));
                }

                boxes.Add(CreateWallSegment(
                    (double)wall.StartX,
                    (double)wall.StartZ,
                    direction_x,
                    direction_z,
                    (double)door.OffsetCentimeters,
                    (double)door.Width,
                    thickness + 4,
                    door_height,
                    door_height / 2,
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
            .Select(wall => wall.Box)
            .ToList();

    /// <summary>
    /// Igual que <see cref="BuildForScene"/>, pero conserva la normal exterior
    /// de cada pared ya trasladada a las coordenadas de la escena.
    /// </summary>
    public static IReadOnlyList<Scene3DWallBox> BuildForSceneDetailed(
        IReadOnlyList<SpaceLayoutItemDto> layout,
        Guid viewed_space_id)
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

            foreach (var wall in BuildDetailed(item, item.Walls))
            {
                boxes.Add(wall with
                {
                    Box = wall.Box with
                    {
                        CenterX = wall.Box.CenterX + offset_x,
                        CenterY = wall.Box.CenterY + offset_y,
                        CenterZ = wall.Box.CenterZ + offset_z
                    }
                });
            }
        }

        return boxes;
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
        bool is_door)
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
        return new Scene3DWallBox(box, space_id, outward_x, outward_z, is_door);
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
