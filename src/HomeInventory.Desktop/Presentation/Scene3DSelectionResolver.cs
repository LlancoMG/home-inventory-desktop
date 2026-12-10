namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Decide qué espacio selecciona un clic en la escena 3D cuando hay muebles
/// dentro de otros. El primer clic selecciona el mueble principal; con él
/// seleccionado, el siguiente clic sobre un sub mueble baja un nivel, y así
/// hasta el más interno. Un clic sobre otro sub mueble del mismo contenedor
/// selecciona ese hermano directamente. Las habitaciones no cuentan como nivel
/// salvo que el clic caiga solo sobre ellas.
/// </summary>
public static class Scene3DSelectionResolver
{
    /// <summary>
    /// Devuelve el espacio a seleccionar. <paramref name="hits_by_distance"/>
    /// son las cajas atravesadas por el rayo del mouse, de la más cercana a la
    /// más lejana; <paramref name="boxes_by_id"/> son todas las cajas de la
    /// escena para recorrer los contenedores.
    /// </summary>
    public static Guid? Resolve(
        IReadOnlyList<Scene3DBox> hits_by_distance,
        IReadOnlyDictionary<Guid, Scene3DBox> boxes_by_id,
        Guid? current_selection)
    {
        var chain = BuildChain(hits_by_distance, boxes_by_id);
        if (chain.Count == 0)
        {
            return null;
        }

        var current_index = current_selection is Guid current
            ? chain.FindIndex(box => box.Id == current)
            : -1;
        if (current_index >= 0)
        {
            return chain[Math.Min(current_index + 1, chain.Count - 1)].Id;
        }

        // Si la selección actual está dentro de un contenedor de la cadena, se
        // queda en su mismo nivel: así se pasa de un sub mueble a su hermano.
        var ancestor_index = FindDeepestAncestorIndex(chain, boxes_by_id, current_selection);
        return ancestor_index >= 0 && ancestor_index + 1 < chain.Count
            ? chain[ancestor_index + 1].Id
            : chain[0].Id;
    }

    /// <summary>
    /// Espacio sobre el que actúa el clic derecho: la selección actual si el
    /// mouse está sobre ella o sobre algo que contiene, y si no el que
    /// elegiría un clic izquierdo.
    /// </summary>
    public static Guid? ResolveContextTarget(
        IReadOnlyList<Scene3DBox> hits_by_distance,
        IReadOnlyDictionary<Guid, Scene3DBox> boxes_by_id,
        Guid? current_selection)
    {
        var chain = BuildChain(hits_by_distance, boxes_by_id);
        if (current_selection is Guid current && chain.Any(box => box.Id == current))
        {
            return current;
        }

        return Resolve(hits_by_distance, boxes_by_id, current_selection);
    }

    /// <summary>
    /// Cadena desde el mueble principal hasta el más interno bajo el mouse.
    /// Se parte de la caja más cercana y se baja por las cajas atravesadas
    /// que están dentro de ella.
    /// </summary>
    public static List<Scene3DBox> BuildChain(
        IReadOnlyList<Scene3DBox> hits_by_distance,
        IReadOnlyDictionary<Guid, Scene3DBox> boxes_by_id)
    {
        var hits = hits_by_distance
            .Where(box => !box.IsFloor)
            .DistinctBy(box => box.Id)
            .ToList();
        if (hits.Count == 0)
        {
            return [];
        }

        var leaf = hits[0];
        while (hits.FirstOrDefault(box => box.Id != leaf.Id && IsDescendant(box, leaf.Id, boxes_by_id)) is { } deeper)
        {
            leaf = deeper;
        }

        var chain = new List<Scene3DBox> { leaf };
        var visited = new HashSet<Guid> { leaf.Id };
        var cursor = leaf;
        while (cursor.ParentId is Guid parent_id
            && visited.Add(parent_id)
            && boxes_by_id.TryGetValue(parent_id, out var parent)
            && !parent.IsFloor)
        {
            chain.Insert(0, parent);
            cursor = parent;
        }

        var without_rooms = chain.Where(box => !box.IsRoom).ToList();
        return without_rooms.Count > 0 ? without_rooms : [leaf];
    }

    private static int FindDeepestAncestorIndex(
        List<Scene3DBox> chain,
        IReadOnlyDictionary<Guid, Scene3DBox> boxes_by_id,
        Guid? current_selection)
    {
        if (current_selection is not Guid current
            || !boxes_by_id.TryGetValue(current, out var selected))
        {
            return -1;
        }

        var ancestors = new HashSet<Guid>();
        var cursor = selected;
        while (cursor.ParentId is Guid parent_id
            && ancestors.Add(parent_id)
            && boxes_by_id.TryGetValue(parent_id, out var parent))
        {
            cursor = parent;
        }

        return chain.FindLastIndex(box => ancestors.Contains(box.Id));
    }

    private static bool IsDescendant(
        Scene3DBox box,
        Guid ancestor_id,
        IReadOnlyDictionary<Guid, Scene3DBox> boxes_by_id)
    {
        var visited = new HashSet<Guid>();
        var cursor = box;
        while (cursor.ParentId is Guid parent_id && visited.Add(parent_id))
        {
            if (parent_id == ancestor_id)
            {
                return true;
            }

            if (!boxes_by_id.TryGetValue(parent_id, out var parent))
            {
                return false;
            }

            cursor = parent;
        }

        return false;
    }
}
