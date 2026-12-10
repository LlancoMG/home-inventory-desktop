using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Convierte el diseño de un espacio en cajas para la escena 3D. Se dibuja el
/// piso del espacio que se está viendo, los hijos y sus descendientes con su
/// color sólido. Los contenedores con contenido se abren a la cámara. Las
/// coordenadas del layout son absolutas; acá se restan las del espacio visto
/// para que la escena empiece en el origen. Un tamaño vacío o negativo no debe
/// hacer desaparecer el espacio: se dibuja con un mínimo visible. La rotación
/// se normaliza a [0, 360).
/// </summary>
public static class Scene3DSceneBuilder
{
    public const double minimum_side_centimeters = 5;

    public const double nested_opacity = 1;

    public const double furniture_container_opacity = 0.35;

    public const double floor_thickness_centimeters = 1;

    public const string floor_color = "#59636F";

    public static IReadOnlyList<Scene3DBox> Build(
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
        var parent_ids = layout
            .Select(item => item.ParentId)
            .OfType<Guid>()
            .ToHashSet();

        if (!spaces_by_id.TryGetValue(viewed_space_id, out var viewed))
        {
            return [];
        }

        var boxes = new List<Scene3DBox>(layout.Count)
        {
            CreateFloor(viewed)
        };

        foreach (var item in layout)
        {
            if (item.Id == viewed.Id)
            {
                continue;
            }

            var depth = DepthFromViewed(item, viewed.Id, spaces_by_id);
            if (depth is null)
            {
                continue;
            }

            var contains_spaces = parent_ids.Contains(item.Id);
            var opacity = contains_spaces && item.Type != SpaceType.Room
                ? furniture_container_opacity
                : depth == 1 ? 1 : nested_opacity;
            boxes.Add(ToBox(
                item,
                viewed,
                opacity,
                is_open_container: item.Type == SpaceType.Room || contains_spaces,
                nesting_depth: depth.Value));
        }

        return boxes;
    }

    public static Scene3DBox ToBox(
        SpaceLayoutItemDto space,
        SpaceLayoutItemDto viewed,
        double opacity,
        bool is_open_container = false,
        int nesting_depth = 0)
    {
        var width = SanitizeSide(space.Width);
        var height = SanitizeSide(space.Height);
        var depth = SanitizeSide(space.Depth);

        return new Scene3DBox(
            space.Id,
            space.Name,
            (double)(space.AbsoluteX - viewed.AbsoluteX) + (width / 2),
            (double)(space.AbsoluteY - viewed.AbsoluteY) + (height / 2),
            (double)(space.AbsoluteZ - viewed.AbsoluteZ) + (depth / 2),
            width,
            height,
            depth,
            NormalizeRotation(space.RotationYDegrees),
            PlanSpaceColor.Normalize(space.Color, space.Type),
            opacity,
            IsFloor: false,
            IsRoom: space.Type == SpaceType.Room,
            IsOpenContainer: is_open_container || space.Type == SpaceType.Room,
            NestingDepth: nesting_depth)
        {
            ShapeKind = space.ShapeKind,
            ShapePoints = space.ShapePoints,
            ParentId = space.ParentId
        };
    }

    /// <summary>
    /// Diseño mínimo para cuando el layout completo no está disponible: el
    /// espacio visto en su posición y sus hijos directos con la posición local
    /// que ya trae el contenido del espacio.
    /// </summary>
    public static IReadOnlyList<SpaceLayoutItemDto> BuildFallbackLayout(
        SpaceDto viewed_space,
        IReadOnlyList<SpaceDto> child_spaces)
    {
        var layout = new List<SpaceLayoutItemDto>(child_spaces.Count + 1)
        {
            ToLayoutItem(
                viewed_space,
                viewed_space.ParentId,
                viewed_space.PositionX,
                viewed_space.PositionY,
                viewed_space.PositionZ)
        };

        foreach (var child in child_spaces)
        {
            layout.Add(ToLayoutItem(
                child,
                viewed_space.Id,
                viewed_space.PositionX + child.PositionX,
                viewed_space.PositionY + child.PositionY,
                viewed_space.PositionZ + child.PositionZ));
        }

        return layout;
    }

    /// <summary>
    /// Piso fino del espacio visto. Su cara superior queda en Y = 0 para que
    /// las cajas de los hijos se apoyen sobre él sin atravesarlo.
    /// </summary>
    public static Scene3DBox CreateFloor(SpaceLayoutItemDto viewed)
    {
        var width = SanitizeSide(viewed.Width);
        var depth = SanitizeSide(viewed.Depth);

        return new Scene3DBox(
            Guid.Empty,
            viewed.Name,
            width / 2,
            -floor_thickness_centimeters / 2,
            depth / 2,
            width,
            floor_thickness_centimeters,
            depth,
            NormalizeRotation(viewed.RotationYDegrees),
            floor_color,
            1,
            IsFloor: true)
        {
            ShapeKind = viewed.ShapeKind,
            ShapePoints = viewed.ShapePoints
        };
    }

    public static double NormalizeRotation(decimal rotation_y_degrees)
    {
        var normalized = (double)(rotation_y_degrees % 360);
        return normalized < 0 ? normalized + 360 : normalized;
    }

    /// <summary>
    /// Nivel de anidamiento respecto del espacio visto. Devuelve null cuando el
    /// espacio no pertenece a su subárbol o cuando la jerarquía tiene un ciclo.
    /// </summary>
    private static int? DepthFromViewed(
        SpaceLayoutItemDto space,
        Guid viewed_space_id,
        IReadOnlyDictionary<Guid, SpaceLayoutItemDto> spaces_by_id)
    {
        var depth = 0;
        var visited = new HashSet<Guid>();
        var cursor = space;

        while (cursor.ParentId is Guid parent_id)
        {
            if (!visited.Add(cursor.Id))
            {
                return null;
            }

            depth++;
            if (parent_id == viewed_space_id)
            {
                return depth;
            }

            if (!spaces_by_id.TryGetValue(parent_id, out cursor))
            {
                return null;
            }
        }

        return null;
    }

    private static SpaceLayoutItemDto ToLayoutItem(
        SpaceDto space,
        Guid? parent_id,
        decimal x,
        decimal y,
        decimal z) =>
        new(
            space.Id,
            parent_id,
            space.Type,
            space.Name,
            space.Color,
            x,
            y,
            z,
            space.Width,
            space.Height,
            space.Depth,
            space.RotationYDegrees,
            space.ShapeKind,
            space.ShapePoints);

    private static double SanitizeSide(decimal side) =>
        side < (decimal)minimum_side_centimeters ? minimum_side_centimeters : (double)side;
}
