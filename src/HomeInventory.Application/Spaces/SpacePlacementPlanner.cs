namespace HomeInventory.Application.Spaces;

/// <summary>Rectángulo ocupado por un espacio hermano, en centímetros relativos al padre.</summary>
public readonly record struct SpacePlacementRect(decimal X, decimal Z, decimal Width, decimal Depth);

/// <summary>
/// Busca una posición válida para un espacio dentro de su padre. Respeta la
/// posición pedida cuando no choca, la acerca a los límites del padre y, si hay
/// solape, recorre una cuadrícula hasta encontrar un hueco libre.
/// </summary>
public static class SpacePlacementPlanner
{
    public const decimal default_step_centimeters = 20m;

    public const decimal minimum_size_centimeters = 1m;

    private const int maximum_candidates_per_axis = 200;

    public static (decimal X, decimal Z) FindPlacement(
        decimal? preferred_x,
        decimal? preferred_z,
        decimal width,
        decimal depth,
        decimal? parent_width,
        decimal? parent_depth,
        IEnumerable<SpacePlacementRect> occupied,
        decimal step_centimeters = default_step_centimeters)
    {
        var safe_width = Math.Max(minimum_size_centimeters, width);
        var safe_depth = Math.Max(minimum_size_centimeters, depth);
        var max_x = parent_width is decimal available_width
            ? Math.Max(0m, available_width - safe_width)
            : (decimal?)null;
        var max_z = parent_depth is decimal available_depth
            ? Math.Max(0m, available_depth - safe_depth)
            : (decimal?)null;

        var requested_x = preferred_x ?? 0m;
        var requested_z = preferred_z ?? 0m;
        var fallback = (Clamp(requested_x, max_x), Clamp(requested_z, max_z));
        var barriers = occupied
            .Where(rect => rect.Width > 0 && rect.Depth > 0)
            .ToList();
        if (IsFree(fallback.Item1, fallback.Item2, safe_width, safe_depth, barriers))
        {
            return fallback;
        }

        var step = step_centimeters > 0 ? step_centimeters : default_step_centimeters;
        var scan_max_x = max_x
            ?? Math.Max(fallback.Item1, barriers.Count == 0 ? fallback.Item1 : barriers.Max(rect => rect.X + rect.Width));
        var scan_max_z = max_z
            ?? Math.Max(fallback.Item2, barriers.Count == 0 ? fallback.Item2 : barriers.Max(rect => rect.Z + rect.Depth));

        var best = fallback;
        var best_distance = DistanceSquared(fallback.Item1, fallback.Item2, requested_x, requested_z);
        var found = false;

        // Los bordes de los vecinos suelen dejar el espacio pegado y sin huecos.
        foreach (var barrier in barriers)
        {
            Consider(barrier.X + barrier.Width, requested_z, requested_x, requested_z);
            Consider(barrier.X, barrier.Z + barrier.Depth, requested_x, requested_z);
            Consider(barrier.X + barrier.Width, barrier.Z, requested_x, requested_z);
        }

        // Los extremos del padre también son candidatos válidos.
        if (max_x is decimal limit_x)
        {
            Consider(limit_x, requested_z, requested_x, requested_z);
        }

        if (max_z is decimal limit_z)
        {
            Consider(requested_x, limit_z, requested_x, requested_z);
        }

        if (max_x is decimal corner_x && max_z is decimal corner_z)
        {
            Consider(corner_x, corner_z, requested_x, requested_z);
        }

        for (var index_x = 0; index_x <= maximum_candidates_per_axis; index_x++)
        {
            var candidate_x = Clamp(index_x * step, max_x);
            for (var index_z = 0; index_z <= maximum_candidates_per_axis; index_z++)
            {
                var candidate_z = Clamp(index_z * step, max_z);
                Consider(candidate_x, candidate_z, requested_x, requested_z);
                if (candidate_z >= scan_max_z)
                {
                    break;
                }
            }

            if (candidate_x >= scan_max_x)
            {
                break;
            }
        }

        return found ? best : fallback;

        void Consider(decimal candidate_x, decimal candidate_z, decimal target_x, decimal target_z)
        {
            var clamped_x = Clamp(candidate_x, max_x);
            var clamped_z = Clamp(candidate_z, max_z);
            if (!IsFree(clamped_x, clamped_z, safe_width, safe_depth, barriers))
            {
                return;
            }

            var distance = DistanceSquared(clamped_x, clamped_z, target_x, target_z);
            if (!found || distance < best_distance)
            {
                best = (clamped_x, clamped_z);
                best_distance = distance;
                found = true;
            }
        }
    }

    private static decimal Clamp(decimal value, decimal? maximum) =>
        maximum is decimal limit
            ? Math.Clamp(value, 0m, limit)
            : Math.Max(0m, value);

    private static bool IsFree(
        decimal x,
        decimal z,
        decimal width,
        decimal depth,
        IReadOnlyList<SpacePlacementRect> barriers)
    {
        foreach (var barrier in barriers)
        {
            if (x < barrier.X + barrier.Width
                && x + width > barrier.X
                && z < barrier.Z + barrier.Depth
                && z + depth > barrier.Z)
            {
                return false;
            }
        }

        return true;
    }

    private static decimal DistanceSquared(decimal x, decimal z, decimal target_x, decimal target_z)
    {
        var delta_x = x - target_x;
        var delta_z = z - target_z;
        return (delta_x * delta_x) + (delta_z * delta_z);
    }
}
