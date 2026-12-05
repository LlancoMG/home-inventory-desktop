using System.Windows.Media.Media3D;

namespace HomeInventory.Desktop.Presentation;

public readonly record struct Scene3DResizeHandle(int XSign, int YSign, int ZSign);

public sealed record Scene3DSpaceTransform(
    Guid SpaceId,
    decimal PositionX,
    decimal PositionY,
    decimal PositionZ,
    decimal Width,
    decimal Height,
    decimal Depth,
    decimal? RotationYDegrees = null);

/// <summary>Calcula los movimientos y redimensionamientos de una caja 3D.</summary>
public static class Scene3DTransformCalculator
{
    public const double minimum_dimension_centimeters = 10;

    public static bool TryIntersectRayPlane(
        Point3D ray_origin,
        Vector3D ray_direction,
        Point3D plane_origin,
        Vector3D plane_normal,
        out Point3D intersection)
    {
        var denominator = Vector3D.DotProduct(ray_direction, plane_normal);
        if (Math.Abs(denominator) < 1e-8)
        {
            intersection = default;
            return false;
        }

        var distance = Vector3D.DotProduct(plane_origin - ray_origin, plane_normal) / denominator;
        if (distance < 0)
        {
            intersection = default;
            return false;
        }

        intersection = ray_origin + (ray_direction * distance);
        return true;
    }

    public static Scene3DBox Move(Scene3DBox box, double x, double y, double z) =>
        box with
        {
            CenterX = box.CenterX + x,
            CenterY = box.CenterY + y,
            CenterZ = box.CenterZ + z
        };

    public static Point3D ResizeHandlePosition(
        Scene3DBox box,
        Scene3DResizeHandle handle,
        double offset_centimeters)
    {
        var local_x = handle.XSign * ((box.Width / 2) + offset_centimeters);
        var local_y = handle.YSign * ((box.Height / 2) + offset_centimeters);
        var local_z = handle.ZSign * ((box.Depth / 2) + offset_centimeters);
        var radians = box.RotationYDegrees * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        return new Point3D(
            box.CenterX + (local_x * cos) + (local_z * sin),
            box.CenterY + local_y,
            box.CenterZ - (local_x * sin) + (local_z * cos));
    }

    public static Scene3DBox Resize(
        Scene3DBox box,
        Scene3DResizeHandle handle,
        Vector3D world_delta)
    {
        var radians = box.RotationYDegrees * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var local_delta_x = (world_delta.X * cos) - (world_delta.Z * sin);
        var local_delta_z = (world_delta.X * sin) + (world_delta.Z * cos);

        var width = Math.Max(
            minimum_dimension_centimeters,
            box.Width + (handle.XSign * local_delta_x));
        var height = Math.Max(
            minimum_dimension_centimeters,
            box.Height + (handle.YSign * world_delta.Y));
        var depth = Math.Max(
            minimum_dimension_centimeters,
            box.Depth + (handle.ZSign * local_delta_z));

        var center_delta_x = handle.XSign * (width - box.Width) / 2;
        var center_delta_y = handle.YSign * (height - box.Height) / 2;
        var center_delta_z = handle.ZSign * (depth - box.Depth) / 2;

        return box with
        {
            CenterX = box.CenterX + (center_delta_x * cos) + (center_delta_z * sin),
            CenterY = box.CenterY + center_delta_y,
            CenterZ = box.CenterZ - (center_delta_x * sin) + (center_delta_z * cos),
            Width = width,
            Height = height,
            Depth = depth
        };
    }
}
