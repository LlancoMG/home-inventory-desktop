using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Presentation;

public sealed record SpaceOption(Guid Id, string DisplayName, SpaceType Type, bool CanStoreItems);

public sealed record SpaceTypeOption(SpaceType Value, string Label);

public static class SpaceOptionsBuilder
{
    public static IReadOnlyList<SpaceOption> Build(IReadOnlyList<SpaceTreeItemDto> tree)
    {
        var options = new List<SpaceOption>();

        void Visit(IReadOnlyList<SpaceTreeItemDto> nodes, int depth)
        {
            foreach (var node in nodes)
            {
                var prefix = depth == 0 ? string.Empty : new string('·', depth) + " ";
                options.Add(new SpaceOption(
                    node.Id,
                    $"{prefix}{node.Name} ({DisplayText.ForSpaceType(node.Type)})",
                    node.Type,
                    IsStorable(node.Type)));
                Visit(node.Children, depth + 1);
            }
        }

        Visit(tree, 0);
        return options;
    }

    /// <summary>
    /// Construye los posibles contenedores de un espacio para la acción de mover.
    /// Excluye el propio espacio y todos sus descendientes para evitar ciclos.
    /// </summary>
    public static IReadOnlyList<SpaceOption> BuildParentOptions(
        IReadOnlyList<SpaceTreeItemDto> tree,
        Guid space_id,
        SpaceType space_type)
    {
        var options = new List<SpaceOption>();

        void Visit(IReadOnlyList<SpaceTreeItemDto> nodes, int depth, bool inside_excluded_space)
        {
            foreach (var node in nodes)
            {
                var is_excluded = inside_excluded_space || node.Id == space_id;

                if (!is_excluded && Space.CanContain(node.Type, space_type))
                {
                    var prefix = depth == 0 ? string.Empty : new string('·', depth) + " ";
                    options.Add(new SpaceOption(
                        node.Id,
                        $"{prefix}{node.Name} ({DisplayText.ForSpaceType(node.Type)})",
                        node.Type,
                        IsStorable(node.Type)));
                }

                Visit(node.Children, depth + 1, is_excluded);
            }
        }

        Visit(tree, 0, false);
        return options;
    }

    public static bool IsStorable(SpaceType type) =>
        type is SpaceType.Room or SpaceType.Furniture or SpaceType.Shelf or SpaceType.Box;

    public static IReadOnlyList<SpaceType> GetAllowedChildTypes(SpaceType? parent_type) =>
        Enum.GetValues<SpaceType>()
            .Where(type => Space.CanContain(parent_type, type))
            .ToList();

    public static string SuggestColor(SpaceType type) =>
        type switch
        {
            SpaceType.Home => "#224488",
            SpaceType.Room => "#4466AA",
            SpaceType.Furniture => "#886644",
            SpaceType.Shelf => "#448866",
            SpaceType.Box => "#995577",
            _ => "#4F8CFF"
        };

    public static (decimal Width, decimal Height, decimal Depth) SuggestDimensions(SpaceType type) =>
        type switch
        {
            SpaceType.Home => (2000, 300, 1500),
            SpaceType.Room => (400, 300, 400),
            SpaceType.Furniture => (150, 200, 60),
            SpaceType.Shelf => (80, 40, 30),
            SpaceType.Box => (40, 30, 30),
            _ => (100, 100, 100)
        };

    public static (decimal PositionX, decimal PositionZ) SuggestNextPosition(int sibling_count) =>
        ((sibling_count % 4) * 320, (sibling_count / 4) * 320);
}
