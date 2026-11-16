namespace HomeInventory.Desktop.Presentation;

/// <summary>Rectángulo de un espacio vecino, en centímetros del plano.</summary>
public readonly record struct PlanNeighborRect(decimal X, decimal Z, decimal Width, decimal Depth);

/// <summary>
/// Convierte el desplazamiento del puntero en centímetros del dominio y aplica
/// los imanes de la cuadrícula. El movimiento nunca deja coordenadas negativas.
/// </summary>
public static class PlanSnapCalculator
{
    /// <summary>Distancia a la que un borde se pega al borde de un vecino.</summary>
    public const double neighbor_snap_threshold_centimeters = 12;

    public static decimal SnapPosition(double value_centimeters, double grid_step_centimeters)
    {
        if (grid_step_centimeters <= 0)
        {
            return Math.Max(0m, Math.Round((decimal)value_centimeters, 1));
        }

        var step = (decimal)grid_step_centimeters;
        var snapped = Math.Round((decimal)value_centimeters / step, MidpointRounding.AwayFromZero) * step;
        return Math.Max(0m, snapped);
    }

    public static (decimal X, decimal Z) CalculateMove(
        decimal origin_x_centimeters,
        decimal origin_z_centimeters,
        double delta_x_pixels,
        double delta_z_pixels,
        double scale,
        double grid_step_centimeters,
        bool snap_to_grid = true)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        var x = (double)origin_x_centimeters + (delta_x_pixels / scale);
        var z = (double)origin_z_centimeters + (delta_z_pixels / scale);

        if (!snap_to_grid)
        {
            return (
                Math.Max(0m, Math.Round((decimal)x, 1)),
                Math.Max(0m, Math.Round((decimal)z, 1)));
        }

        return (
            SnapPosition(x, grid_step_centimeters),
            SnapPosition(z, grid_step_centimeters));
    }

    /// <summary>
    /// Pega el borde del espacio que se mueve al borde del vecino más cercano
    /// cuando está a menos de <paramref name="threshold_centimeters"/>. Así los
    /// espacios quedan unidos sin superponerse.
    /// </summary>
    public static (decimal X, decimal Z) SnapToNeighbors(
        decimal position_x,
        decimal position_z,
        decimal width,
        decimal depth,
        IEnumerable<PlanNeighborRect> neighbors,
        double threshold_centimeters = neighbor_snap_threshold_centimeters)
    {
        if (threshold_centimeters <= 0)
        {
            return (position_x, position_z);
        }

        var threshold = (decimal)threshold_centimeters;
        var best_x = position_x;
        var best_x_distance = threshold;
        var best_z = position_z;
        var best_z_distance = threshold;

        foreach (var neighbor in neighbors)
        {
            TryCloser(position_x, width, neighbor.X, neighbor.Width, ref best_x, ref best_x_distance);
            TryCloser(
                position_z,
                depth,
                neighbor.Z,
                neighbor.Depth,
                ref best_z,
                ref best_z_distance);
        }

        return (Math.Max(0m, best_x), Math.Max(0m, best_z));
    }

    private static void TryCloser(
        decimal position,
        decimal size,
        decimal neighbor_position,
        decimal neighbor_size,
        ref decimal best_position,
        ref decimal best_distance)
    {
        // Bordes que pueden coincidir: pegado por la izquierda, por la derecha,
        // alineado por el inicio y alineado por el final.
        ReadOnlySpan<decimal> candidates =
        [
            neighbor_position + neighbor_size,
            neighbor_position - size,
            neighbor_position,
            neighbor_position + neighbor_size - size
        ];

        foreach (var candidate in candidates)
        {
            var distance = Math.Abs(candidate - position);
            if (distance < best_distance)
            {
                best_position = candidate;
                best_distance = distance;
            }
        }
    }
}
