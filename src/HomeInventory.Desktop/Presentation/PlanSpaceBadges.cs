using HomeInventory.Application.Items;

namespace HomeInventory.Desktop.Presentation;

/// <summary>Peor estado de los artículos dentro de un espacio.</summary>
public enum PlanBadgeSeverity
{
    None = 0,
    Warning = 1,
    Danger = 2
}

/// <summary>Insignia de un espacio del plano: cuántos artículos guarda y su estado.</summary>
public sealed record PlanSpaceBadge(int ItemCount, PlanBadgeSeverity Severity, string ToolTip)
{
    public static PlanSpaceBadge Empty { get; } = new(0, PlanBadgeSeverity.None, string.Empty);
}

/// <summary>
/// Calcula las insignias del plano (T-12.12) con una sola pasada sobre la lista
/// de artículos: cada artículo suma en sus espacios y en todos sus contenedores
/// (<see cref="ItemListRowDto.ContainingSpaceIds"/>), así un mueble cuenta lo
/// que hay en sus estantes y cajas.
/// </summary>
public static class PlanSpaceBadges
{
    public static IReadOnlyDictionary<Guid, PlanSpaceBadge> Build(
        IReadOnlyList<ItemListRowDto> items,
        DateOnly today)
    {
        var counts = new Dictionary<Guid, (int Items, int Expired, int Expiring, int Low)>();
        foreach (var item in items)
        {
            if (item.ContainingSpaceIds is not { Count: > 0 } space_ids)
            {
                continue;
            }

            var is_expired = item.NearestExpiry is DateOnly expiry && expiry < today;
            var is_expiring = !is_expired && item.IsExpiringSoon;
            var is_low = item.IsLowStock || item.IsOutOfStock;
            foreach (var space_id in space_ids)
            {
                counts.TryGetValue(space_id, out var current);
                counts[space_id] = (
                    current.Items + 1,
                    current.Expired + (is_expired ? 1 : 0),
                    current.Expiring + (is_expiring ? 1 : 0),
                    current.Low + (is_low ? 1 : 0));
            }
        }

        return counts.ToDictionary(
            pair => pair.Key,
            pair => new PlanSpaceBadge(
                pair.Value.Items,
                pair.Value.Expired > 0
                    ? PlanBadgeSeverity.Danger
                    : pair.Value.Expiring > 0 || pair.Value.Low > 0
                        ? PlanBadgeSeverity.Warning
                        : PlanBadgeSeverity.None,
                BuildToolTip(pair.Value)));
    }

    private static string BuildToolTip((int Items, int Expired, int Expiring, int Low) count)
    {
        var parts = new List<string> { count.Items == 1 ? "1 artículo" : $"{count.Items} artículos" };
        if (count.Expired > 0)
        {
            parts.Add($"{count.Expired} vencido(s)");
        }

        if (count.Expiring > 0)
        {
            parts.Add($"{count.Expiring} por vencer");
        }

        if (count.Low > 0)
        {
            parts.Add($"{count.Low} bajo el mínimo");
        }

        return string.Join(" · ", parts);
    }
}
