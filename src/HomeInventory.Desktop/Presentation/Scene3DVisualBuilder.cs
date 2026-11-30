using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Cara lateral de una habitación abierta. Conserva el modelo, la normal
/// exterior ya girada con el espacio y el centro de la cara en coordenadas de
/// la escena para decidir si la cámara la mira desde afuera.
/// </summary>
public sealed record Scene3DFace(
    GeometryModel3D Model,
    double OutwardX,
    double OutwardZ,
    double CenterX,
    double CenterZ);

/// <summary>Modelo 3D de una caja junto con su caja de origen.</summary>
public sealed record Scene3DVisual(
    Scene3DBox Box,
    ModelVisual3D Visual,
    GeometryModel3D Model,
    IReadOnlyList<Scene3DFace> Faces,
    IReadOnlyList<GeometryModel3D> Models);

/// <summary>
/// Construye los modelos WPF de la escena 3D: una malla con normales por cara,
/// el material difuso del color del espacio con su opacidad, los resaltados de
/// selección y búsqueda, y la rotación alrededor del centro. Las habitaciones
/// se construyen como cinco caras separadas (piso y cuatro paredes) para poder
/// ocultar las cercanas y dejar ver el interior. Se separa de la ventana para
/// poder probar la geometría sin abrir WPF.
/// </summary>
public static class Scene3DVisualBuilder
{
    public static IReadOnlyList<Scene3DVisual> Build(IReadOnlyList<Scene3DBox> boxes) =>
        boxes.Select(BuildVisual).ToList();

    public static Scene3DVisual BuildVisual(Scene3DBox box)
    {
        var material = CreateMaterial(box.Color, is_selected: false, box.Opacity);
        var transform = CreateRotation(box);

        if (box.IsRoom)
        {
            var (faces, models) = BuildRoomFaces(box, material, transform);
            var group = new Model3DGroup();
            foreach (var room_model in models)
            {
                group.Children.Add(room_model);
            }

            var room_visual = new ModelVisual3D { Content = group };
            return new Scene3DVisual(box, room_visual, models[0], faces, models);
        }

        var model = new GeometryModel3D(CreateBoxMesh(box), material)
        {
            BackMaterial = material,
            Transform = transform
        };
        var visual = new ModelVisual3D { Content = model };
        return new Scene3DVisual(box, visual, model, [], [model]);
    }

    /// <summary>
    /// Visual de un marcador de artículo: un cubo pequeño con un brillo dorado
    /// para que se distinga sobre cualquier color de contenedor.
    /// </summary>
    public static ModelVisual3D CreateMarkerVisual(Scene3DItemMarker marker)
    {
        var material = CreateMarkerMaterial();
        var box = new Scene3DBox(
            marker.SpaceId,
            string.Empty,
            marker.CenterX,
            marker.CenterY,
            marker.CenterZ,
            marker.Size,
            marker.Size,
            marker.Size,
            0,
            "#FFD54F");
        var model = new GeometryModel3D(CreateBoxMesh(box), material)
        {
            BackMaterial = material
        };
        return new ModelVisual3D { Content = model };
    }

    public static Material CreateMarkerMaterial()
    {
        var diffuse_brush = new SolidColorBrush(Color.FromRgb(0xFF, 0xD5, 0x4F));
        diffuse_brush.Freeze();
        var glow_brush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xE0, 0x80));
        glow_brush.Freeze();

        var material = new MaterialGroup();
        material.Children.Add(new DiffuseMaterial(diffuse_brush));
        material.Children.Add(new EmissiveMaterial(glow_brush));
        material.Freeze();
        return material;
    }

    public static Material CreateMaterial(
        string color,
        bool is_selected,
        double opacity = 1,
        bool is_search_result = false)
    {
        var alpha = (byte)Math.Clamp((int)Math.Round(opacity * 255), 0, 255);
        var color_value = PlanSpaceColor.TryParse(color, out var red, out var green, out var blue)
            ? Color.FromArgb(alpha, red, green, blue)
            : Color.FromArgb(alpha, 0x4F, 0x8C, 0xFF);
        var diffuse_brush = new SolidColorBrush(color_value);
        diffuse_brush.Freeze();

        var material = new MaterialGroup();
        material.Children.Add(new DiffuseMaterial(diffuse_brush));

        if (is_selected)
        {
            var highlight_brush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
            highlight_brush.Freeze();
            material.Children.Add(new EmissiveMaterial(highlight_brush));
        }

        if (is_search_result)
        {
            // Dorado suave para distinguir el espacio encontrado por búsqueda
            // de la selección manual, que se resalta en blanco.
            var search_brush = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xD5, 0x4F));
            search_brush.Freeze();
            material.Children.Add(new EmissiveMaterial(search_brush));
        }

        material.Freeze();
        return material;
    }

    private static (IReadOnlyList<Scene3DFace> Faces, IReadOnlyList<GeometryModel3D> Models)
        BuildRoomFaces(Scene3DBox box, Material material, Transform3D transform)
    {
        var min_x = box.CenterX - (box.Width / 2);
        var max_x = box.CenterX + (box.Width / 2);
        var min_y = box.CenterY - (box.Height / 2);
        var max_y = box.CenterY + (box.Height / 2);
        var min_z = box.CenterZ - (box.Depth / 2);
        var max_z = box.CenterZ + (box.Depth / 2);

        var faces = new List<Scene3DFace>(4);
        var models = new List<GeometryModel3D>(5);

        AddSideFace(
            faces,
            models,
            box,
            material,
            transform,
            [new(min_x, min_y, max_z), new(max_x, min_y, max_z), new(max_x, max_y, max_z), new(min_x, max_y, max_z)],
            new Vector3D(0, 0, 1),
            box.CenterX,
            max_z);
        AddSideFace(
            faces,
            models,
            box,
            material,
            transform,
            [new(max_x, min_y, min_z), new(min_x, min_y, min_z), new(min_x, max_y, min_z), new(max_x, max_y, min_z)],
            new Vector3D(0, 0, -1),
            box.CenterX,
            min_z);
        AddSideFace(
            faces,
            models,
            box,
            material,
            transform,
            [new(min_x, min_y, min_z), new(min_x, min_y, max_z), new(min_x, max_y, max_z), new(min_x, max_y, min_z)],
            new Vector3D(-1, 0, 0),
            min_x,
            box.CenterZ);
        AddSideFace(
            faces,
            models,
            box,
            material,
            transform,
            [new(max_x, min_y, max_z), new(max_x, min_y, min_z), new(max_x, max_y, min_z), new(max_x, max_y, max_z)],
            new Vector3D(1, 0, 0),
            max_x,
            box.CenterZ);

        // El piso se conserva siempre visible y no participa del corte; el
        // techo no se dibuja para que la habitación quede abierta por arriba.
        models.Add(CreateFaceModel(
            [new(min_x, min_y, min_z), new(max_x, min_y, min_z), new(max_x, min_y, max_z), new(min_x, min_y, max_z)],
            new Vector3D(0, -1, 0),
            material,
            transform));

        return (faces, models);
    }

    private static void AddSideFace(
        List<Scene3DFace> faces,
        List<GeometryModel3D> models,
        Scene3DBox box,
        Material material,
        Transform3D transform,
        Point3D[] corners,
        Vector3D normal,
        double center_x,
        double center_z)
    {
        var model = CreateFaceModel(corners, normal, material, transform);
        models.Add(model);
        var (rotated_x, rotated_z) = RotatePoint(
            center_x,
            center_z,
            box.CenterX,
            box.CenterZ,
            box.RotationYDegrees);
        var (outward_x, outward_z) = RotateNormal(
            normal.X,
            normal.Z,
            box.RotationYDegrees);
        faces.Add(new Scene3DFace(model, outward_x, outward_z, rotated_x, rotated_z));
    }

    private static GeometryModel3D CreateFaceModel(
        Point3D[] corners,
        Vector3D normal,
        Material material,
        Transform3D transform) =>
        new(CreateFaceMesh(corners, normal), material)
        {
            BackMaterial = material,
            Transform = transform
        };

    private static MeshGeometry3D CreateFaceMesh(Point3D[] corners, Vector3D normal)
    {
        var positions = new Point3DCollection(corners.Length);
        var normals = new Vector3DCollection(corners.Length);
        foreach (var corner in corners)
        {
            positions.Add(corner);
            normals.Add(normal);
        }

        var indices = new Int32Collection(6);
        indices.Add(0);
        indices.Add(1);
        indices.Add(2);
        indices.Add(0);
        indices.Add(2);
        indices.Add(3);

        var mesh = new MeshGeometry3D
        {
            Positions = positions,
            Normals = normals,
            TriangleIndices = indices
        };
        mesh.Freeze();
        return mesh;
    }

    private static Transform3D CreateRotation(Scene3DBox box) =>
        new RotateTransform3D(
            new AxisAngleRotation3D(new Vector3D(0, 1, 0), box.RotationYDegrees),
            new Point3D(box.CenterX, box.CenterY, box.CenterZ));

    private static (double X, double Z) RotatePoint(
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

    private static (double X, double Z) RotateNormal(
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

    public static MeshGeometry3D CreateBoxMesh(Scene3DBox box)
    {
        var min_x = box.CenterX - (box.Width / 2);
        var max_x = box.CenterX + (box.Width / 2);
        var min_y = box.CenterY - (box.Height / 2);
        var max_y = box.CenterY + (box.Height / 2);
        var min_z = box.CenterZ - (box.Depth / 2);
        var max_z = box.CenterZ + (box.Depth / 2);

        var positions = new Point3DCollection(24);
        var normals = new Vector3DCollection(24);
        var indices = new Int32Collection(36);

        AddFace(
            positions,
            normals,
            indices,
            [new(min_x, min_y, max_z), new(max_x, min_y, max_z), new(max_x, max_y, max_z), new(min_x, max_y, max_z)],
            new Vector3D(0, 0, 1));
        AddFace(
            positions,
            normals,
            indices,
            [new(max_x, min_y, min_z), new(min_x, min_y, min_z), new(min_x, max_y, min_z), new(max_x, max_y, min_z)],
            new Vector3D(0, 0, -1));
        AddFace(
            positions,
            normals,
            indices,
            [new(min_x, min_y, min_z), new(min_x, min_y, max_z), new(min_x, max_y, max_z), new(min_x, max_y, min_z)],
            new Vector3D(-1, 0, 0));
        AddFace(
            positions,
            normals,
            indices,
            [new(max_x, min_y, max_z), new(max_x, min_y, min_z), new(max_x, max_y, min_z), new(max_x, max_y, max_z)],
            new Vector3D(1, 0, 0));
        AddFace(
            positions,
            normals,
            indices,
            [new(min_x, max_y, max_z), new(max_x, max_y, max_z), new(max_x, max_y, min_z), new(min_x, max_y, min_z)],
            new Vector3D(0, 1, 0));
        AddFace(
            positions,
            normals,
            indices,
            [new(min_x, min_y, min_z), new(max_x, min_y, min_z), new(max_x, min_y, max_z), new(min_x, min_y, max_z)],
            new Vector3D(0, -1, 0));

        var mesh = new MeshGeometry3D
        {
            Positions = positions,
            Normals = normals,
            TriangleIndices = indices
        };
        mesh.Freeze();
        return mesh;
    }

    private static void AddFace(
        Point3DCollection positions,
        Vector3DCollection normals,
        Int32Collection indices,
        Point3D[] corners,
        Vector3D normal)
    {
        var start = positions.Count;
        foreach (var corner in corners)
        {
            positions.Add(corner);
            normals.Add(normal);
        }

        indices.Add(start);
        indices.Add(start + 1);
        indices.Add(start + 2);
        indices.Add(start);
        indices.Add(start + 2);
        indices.Add(start + 3);
    }
}
