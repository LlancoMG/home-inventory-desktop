namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Distribuye marcadores de artículos sobre cada caja: una rejilla centrada,
/// apoyada sobre la cara superior y rotada con el espacio. La cantidad se limita
/// para no llenar la escena; el encabezado muestra el total real al seleccionar
/// el contenedor.
/// </summary>
public static class Scene3DItemMarkerPlanner
{
    public const double marker_size_centimeters = 4;

    public const double marker_lift_centimeters = 1;

    public const int maximum_markers_per_space = 9;

    public const double marker_spacing_factor = 1.8;

    public static IReadOnlyList<Scene3DItemMarker> Build(
        IReadOnlyList<Scene3DBox> boxes,
        IReadOnlyDictionary<Guid, int> item_counts)
    {
        if (boxes.Count == 0 || item_counts.Count == 0)
        {
            return [];
        }

        var markers = new List<Scene3DItemMarker>();
        foreach (var box in boxes)
        {
            if (!item_counts.TryGetValue(box.Id, out var count) || count <= 0)
            {
                continue;
            }

            var visible_count = Math.Min(count, maximum_markers_per_space);
            var columns = (int)Math.Ceiling(Math.Sqrt(visible_count));
            var rows = (int)Math.Ceiling(visible_count / (double)columns);
            var spacing_x = Math.Min(
                marker_size_centimeters * marker_spacing_factor,
                box.Width / columns);
            var spacing_z = Math.Min(
                marker_size_centimeters * marker_spacing_factor,
                box.Depth / rows);
            var radians = box.RotationYDegrees * Math.PI / 180;
            var cos = Math.Cos(radians);
            var sin = Math.Sin(radians);

            for (var index = 0; index < visible_count; index++)
            {
                var column = index % columns;
                var row = index / columns;
                var offset_x = (column - ((columns - 1) / 2.0)) * spacing_x;
                var offset_z = (row - ((rows - 1) / 2.0)) * spacing_z;

                markers.Add(new Scene3DItemMarker(
                    box.Id,
                    box.CenterX + (offset_x * cos) + (offset_z * sin),
                    box.CenterY + (box.Height / 2)
                        + marker_lift_centimeters
                        + (marker_size_centimeters / 2),
                    box.CenterZ - (offset_x * sin) + (offset_z * cos),
                    marker_size_centimeters));
            }
        }

        return markers;
    }
}
