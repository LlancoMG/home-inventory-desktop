using HomeInventory.Application.Spaces;

namespace HomeInventory.Desktop.Presentation;

public sealed record PlanWallLine(
    double X1,
    double Y1,
    double X2,
    double Y2,
    double Thickness,
    int WallIndex = -1,
    string Color = "#8A94A3",
    bool IsSelected = false);

public sealed record PlanWallHandle(
    double Left,
    double Top,
    int WallIndex,
    bool IsStart);

/// <summary>
/// Hoja de una puerta dibujada como una línea perpendicular al muro, con el
/// arco de apertura de un plano real (T-12.12): de la punta de la hoja al otro
/// lado del vano. <c>Swing</c> es el arco en el formato de <c>Path.Data</c>.
/// </summary>
public sealed record PlanDoorLeaf(
    double X1,
    double Y1,
    double X2,
    double Y2,
    string Swing = "");

public sealed record PlanOpeningsGeometry(
    IReadOnlyList<PlanWallLine> Walls,
    IReadOnlyList<PlanDoorLeaf> Doors);

/// <summary>
/// Convierte las paredes persistidas del espacio visto a píxeles del plano 2D.
/// Cada puerta deja un hueco en el muro y se dibuja su hoja abierta.
/// </summary>
public static class PlanOpeningsBuilder
{
    public const double minimum_thickness_pixels = 2.5;

    public static PlanOpeningsGeometry Build(
        IReadOnlyList<SpaceWallDto> walls,
        double scale,
        double origin_x = PlanLayoutCalculator.margin,
        double origin_y = PlanLayoutCalculator.margin,
        string wall_color = "#8A94A3",
        int selected_wall_index = -1)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "La escala debe ser mayor que cero.");
        }

        var wall_lines = new List<PlanWallLine>();
        var door_leaves = new List<PlanDoorLeaf>();

        for (var wall_index = 0; wall_index < walls.Count; wall_index++)
        {
            var wall = walls[wall_index];
            var thickness = Math.Max(minimum_thickness_pixels, (double)wall.Thickness * scale);
            foreach (var (start, end) in SpaceOpeningGeometry.GetSolidSegments(wall))
            {
                var (start_x, start_z) = SpaceOpeningGeometry.PointAt(wall, start);
                var (end_x, end_z) = SpaceOpeningGeometry.PointAt(wall, end);
                wall_lines.Add(new PlanWallLine(
                    origin_x + ((double)start_x * scale),
                    origin_y + ((double)start_z * scale),
                    origin_x + ((double)end_x * scale),
                    origin_y + ((double)end_z * scale),
                    thickness,
                    wall_index,
                    wall_color,
                    wall_index == selected_wall_index));
            }

            var length = SpaceOpeningGeometry.Length(wall);
            if (length <= 0)
            {
                continue;
            }

            var direction_x = (double)(wall.EndX - wall.StartX) / (double)length;
            var direction_z = (double)(wall.EndZ - wall.StartZ) / (double)length;

            foreach (var door in wall.Doors)
            {
                if (door.IsOpening)
                {
                    continue;
                }

                var (door_x, door_z) = SpaceOpeningGeometry.PointAt(
                    wall,
                    door.OffsetCentimeters);
                var hinge_x = origin_x + ((double)door_x * scale);
                var hinge_y = origin_y + ((double)door_z * scale);
                var tip_x = origin_x + (((double)door_x + (-direction_z * (double)door.Width)) * scale);
                var tip_y = origin_y + (((double)door_z + (direction_x * (double)door.Width)) * scale);
                var closed_x = origin_x + (((double)door_x + (direction_x * (double)door.Width)) * scale);
                var closed_y = origin_y + (((double)door_z + (direction_z * (double)door.Width)) * scale);
                door_leaves.Add(new PlanDoorLeaf(
                    hinge_x,
                    hinge_y,
                    tip_x,
                    tip_y,
                    BuildSwing(hinge_x, hinge_y, tip_x, tip_y, closed_x, closed_y)));
            }
        }

        return new PlanOpeningsGeometry(wall_lines, door_leaves);
    }

    /// <summary>
    /// Cuarto de círculo con centro en la bisagra, desde la punta de la hoja
    /// abierta hasta donde llega cerrada. El sentido sale del producto vectorial
    /// para que el arco quede siempre del lado de la hoja.
    /// </summary>
    public static string BuildSwing(
        double hinge_x,
        double hinge_y,
        double tip_x,
        double tip_y,
        double closed_x,
        double closed_y)
    {
        var radius = Math.Sqrt(Math.Pow(tip_x - hinge_x, 2) + Math.Pow(tip_y - hinge_y, 2));
        if (radius < 0.5)
        {
            return string.Empty;
        }

        var cross = ((tip_x - hinge_x) * (closed_y - hinge_y)) - ((tip_y - hinge_y) * (closed_x - hinge_x));
        var sweep = cross > 0 ? 1 : 0;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        return string.Create(
            culture,
            $"M {tip_x:0.##},{tip_y:0.##} A {radius:0.##},{radius:0.##} 0 0 {sweep} {closed_x:0.##},{closed_y:0.##}");
    }
}
