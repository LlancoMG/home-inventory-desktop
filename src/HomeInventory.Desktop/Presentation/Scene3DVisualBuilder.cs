using System.Windows.Media;
using System.Windows.Media.Media3D;
using HomeInventory.Domain.Spaces;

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
    double CenterZ,
    double HalfSpan = double.PositiveInfinity);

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
/// selección y búsqueda, y la rotación alrededor del centro. Los contenedores
/// con contenido se construyen como caras separadas para ocultar las cercanas
/// y dejar ver el interior. Se separa de la ventana para probar la geometría.
/// </summary>
public static class Scene3DVisualBuilder
{
    public const double room_floor_elevation_tolerance_centimeters = 0.1;
    public const double floor_contact_offset_centimeters = 0.1;

    /// <summary>
    /// Separación horizontal extra por cada nivel de anidamiento. Un mueble
    /// apoyado contra la pared de su contenedor tendría la cara en el mismo
    /// plano que la del padre y el búfer de profundidad las alternaría
    /// (parpadeo). Con 5 mm por nivel (más que el desfase máximo entre hermanos) la cara interior siempre queda detrás.
    /// </summary>
    public const double nested_inset_step_centimeters = 0.5;

    /// <summary>
    /// Paso de la separación determinista entre hermanos. Dos muebles del
    /// mismo nivel con medidas y posición iguales (por ejemplo, recién
    /// creados en el origen) serían coplanares; cada uno recibe un desfase
    /// distinto según su identificador para que nunca coincidan.
    /// </summary>
    public const double sibling_inset_step_centimeters = 0.08;

    private const int sibling_inset_variants = 5;
    private const int ellipse_segments = 64;

    public static IReadOnlyList<Scene3DVisual> Build(IReadOnlyList<Scene3DBox> boxes) =>
        boxes.Select(BuildVisual).ToList();

    public static bool IsTranslucent(Scene3DBox box) => box.Opacity < 1;

    /// <summary>
    /// Orden de dibujo de las cajas translúcidas. WPF no ordena las
    /// transparencias: si un contenedor translúcido se dibuja antes que su
    /// contenido, su profundidad tapa a los muebles interiores y, al girar la
    /// cámara, aparecen y desaparecen. Se dibujan al final y de adentro hacia
    /// afuera (mayor anidamiento primero) para que cada vidrio se mezcle sobre
    /// lo que ya contiene.
    /// </summary>
    public static IReadOnlyList<T> OrderTranslucentForDrawing<T>(
        IEnumerable<T> items,
        Func<T, Scene3DBox> box_selector) =>
        items
            .Where(item => IsTranslucent(box_selector(item)))
            .OrderByDescending(item => box_selector(item).NestingDepth)
            .ToList();

    public static Scene3DVisual BuildVisual(Scene3DBox box)
    {
        var material = CreateMaterial(
            box.IsFloor ? Scene3DSceneBuilder.floor_color : box.Color,
            is_selected: false,
            box.Opacity);
        var transform = CreateRotation(box);

        if (box.IsOpenContainer)
        {
            var (faces, models) = BuildOpenContainerFaces(box, material, transform);
            var group = new Model3DGroup();
            foreach (var room_model in models)
            {
                group.Children.Add(room_model);
            }

            var room_visual = new ModelVisual3D { Content = group };
            return new Scene3DVisual(box, room_visual, models[0], faces, models);
        }

        var mesh = box.ShapeKind == SpaceShapeKind.Rectangle
            ? CreateBoxMesh(box)
            : CreateShapePrismMesh(box);
        var model = new GeometryModel3D(mesh, material)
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
        BuildOpenContainerFaces(Scene3DBox box, Material material, Transform3D transform)
    {
        if (box.ShapeKind != SpaceShapeKind.Rectangle)
        {
            return BuildOpenContainerShapeFaces(box, material, transform);
        }

        var min_x = box.CenterX - (box.Width / 2);
        var max_x = box.CenterX + (box.Width / 2);
        var min_y = box.CenterY - (box.Height / 2);
        var max_y = box.CenterY + (box.Height / 2);
        var visual_layer_offset = box.NestingDepth * floor_contact_offset_centimeters;
        min_y += visual_layer_offset + floor_contact_offset_centimeters;
        max_y += visual_layer_offset + floor_contact_offset_centimeters;
        var floor_y = min_y - (box.NestingDepth > 0 ? floor_contact_offset_centimeters : 0);
        var min_z = box.CenterZ - (box.Depth / 2);
        var max_z = box.CenterZ + (box.Depth / 2);

        // Todas las caras se separan un poco del borde lógico, incluidas las de
        // habitación. Dos habitaciones contiguas comparten el mismo plano y, si
        // ambas caras coincidieran, el búfer de profundidad las alternaría y la
        // vista parpadearía al girar la cámara. La separación es invisible a
        // simple vista y no afecta a la selección ni a las colisiones.
        var inset = CalculateHorizontalInset(box);
        min_x += inset;
        max_x -= inset;
        min_z += inset;
        max_z -= inset;
        max_y -= CalculateTopInset(box, max_y - min_y);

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
            max_z,
            box.Width / 2);
        AddSideFace(
            faces,
            models,
            box,
            material,
            transform,
            [new(max_x, min_y, min_z), new(min_x, min_y, min_z), new(min_x, max_y, min_z), new(max_x, max_y, min_z)],
            new Vector3D(0, 0, -1),
            box.CenterX,
            min_z,
            box.Width / 2);
        AddSideFace(
            faces,
            models,
            box,
            material,
            transform,
            [new(min_x, min_y, min_z), new(min_x, min_y, max_z), new(min_x, max_y, max_z), new(min_x, max_y, min_z)],
            new Vector3D(-1, 0, 0),
            min_x,
            box.CenterZ,
            box.Depth / 2);
        AddSideFace(
            faces,
            models,
            box,
            material,
            transform,
            [new(max_x, min_y, max_z), new(max_x, min_y, min_z), new(max_x, max_y, min_z), new(max_x, max_y, max_z)],
            new Vector3D(1, 0, 0),
            max_x,
            box.CenterZ,
            box.Depth / 2);

        models.Add(CreateFaceModel(
            [new(min_x, floor_y, min_z), new(max_x, floor_y, min_z), new(max_x, floor_y, max_z), new(min_x, floor_y, max_z)],
            new Vector3D(0, -1, 0),
            material,
            transform));

        return (faces, models);
    }

    private static (IReadOnlyList<Scene3DFace> Faces, IReadOnlyList<GeometryModel3D> Models)
        BuildOpenContainerShapeFaces(Scene3DBox box, Material material, Transform3D transform)
    {
        var min_y = box.CenterY - (box.Height / 2);
        var max_y = box.CenterY + (box.Height / 2);
        var visual_layer_offset = box.NestingDepth * floor_contact_offset_centimeters;
        min_y += visual_layer_offset + floor_contact_offset_centimeters;
        max_y += visual_layer_offset + floor_contact_offset_centimeters;
        var floor_y = min_y - (box.NestingDepth > 0 ? floor_contact_offset_centimeters : 0);
        max_y -= CalculateTopInset(box, max_y - min_y);
        var boundary = GetBoundaryPoints(box, CalculateHorizontalInset(box));
        var orientation = CalculateSignedArea(boundary) >= 0 ? 1 : -1;
        var faces = new List<Scene3DFace>(boundary.Count);
        var models = new List<GeometryModel3D>(boundary.Count + 1);

        for (var index = 0; index < boundary.Count; index++)
        {
            var start = boundary[index];
            var end = boundary[(index + 1) % boundary.Count];
            var direction_x = end.X - start.X;
            var direction_z = end.Z - start.Z;
            var length = Math.Sqrt((direction_x * direction_x) + (direction_z * direction_z));
            if (length <= 0.001)
            {
                continue;
            }

            var outward_x = orientation * direction_z / length;
            var outward_z = -orientation * direction_x / length;
            AddSideFace(
                faces,
                models,
                box,
                material,
                transform,
                CreateSideCorners(start, end, min_y, max_y, orientation),
                new Vector3D(outward_x, 0, outward_z),
                (start.X + end.X) / 2,
                (start.Z + end.Z) / 2,
                length / 2);
        }

        models.Add(CreateSurfaceModel(
            boundary,
            floor_y,
            new Vector3D(0, -1, 0),
            material,
            transform));
        return (faces, models);
    }

    private static MeshGeometry3D CreateShapePrismMesh(Scene3DBox box)
    {
        var inset = !box.IsFloor && box.Id != Guid.Empty
            ? CalculateHorizontalInset(box)
            : 0;
        var boundary = GetBoundaryPoints(box, inset);
        var orientation = CalculateSignedArea(boundary) >= 0 ? 1 : -1;
        var min_y = box.CenterY - (box.Height / 2);
        var max_y = box.CenterY + (box.Height / 2);
        if (!box.IsFloor && min_y <= room_floor_elevation_tolerance_centimeters)
        {
            min_y += floor_contact_offset_centimeters;
            max_y += floor_contact_offset_centimeters;
        }

        if (!box.IsFloor)
        {
            var visual_layer_offset = box.NestingDepth * floor_contact_offset_centimeters;
            min_y += visual_layer_offset;
            max_y += visual_layer_offset;
            max_y -= CalculateTopInset(box, max_y - min_y);
        }

        var positions = new Point3DCollection();
        var normals = new Vector3DCollection();
        var indices = new Int32Collection();
        for (var index = 0; index < boundary.Count; index++)
        {
            var start = boundary[index];
            var end = boundary[(index + 1) % boundary.Count];
            var direction_x = end.X - start.X;
            var direction_z = end.Z - start.Z;
            var length = Math.Sqrt((direction_x * direction_x) + (direction_z * direction_z));
            if (length <= 0.001)
            {
                continue;
            }

            AddFace(
                positions,
                normals,
                indices,
                CreateSideCorners(start, end, min_y, max_y, orientation),
                new Vector3D(orientation * direction_z / length, 0, -orientation * direction_x / length));
        }

        AddSurface(
            positions,
            normals,
            indices,
            boundary,
            max_y,
            new Vector3D(0, 1, 0),
            reverse_winding: orientation > 0);
        AddSurface(
            positions,
            normals,
            indices,
            boundary,
            min_y,
            new Vector3D(0, -1, 0),
            reverse_winding: orientation < 0);

        var mesh = new MeshGeometry3D
        {
            Positions = positions,
            Normals = normals,
            TriangleIndices = indices
        };
        mesh.Freeze();
        return mesh;
    }

    private static GeometryModel3D CreateSurfaceModel(
        IReadOnlyList<(double X, double Z)> boundary,
        double y,
        Vector3D normal,
        Material material,
        Transform3D transform)
    {
        var positions = new Point3DCollection();
        var normals = new Vector3DCollection();
        var indices = new Int32Collection();
        AddSurface(
            positions,
            normals,
            indices,
            boundary,
            y,
            normal,
            reverse_winding: normal.Y * CalculateSignedArea(boundary) > 0);
        var mesh = new MeshGeometry3D
        {
            Positions = positions,
            Normals = normals,
            TriangleIndices = indices
        };
        mesh.Freeze();
        return new GeometryModel3D(mesh, material)
        {
            BackMaterial = material,
            Transform = transform
        };
    }

    private static void AddSurface(
        Point3DCollection positions,
        Vector3DCollection normals,
        Int32Collection indices,
        IReadOnlyList<(double X, double Z)> boundary,
        double y,
        Vector3D normal,
        bool reverse_winding)
    {
        foreach (var triangle in Triangulate(boundary))
        {
            var start = positions.Count;
            var vertices = reverse_winding
                ? new[] { triangle.A, triangle.C, triangle.B }
                : new[] { triangle.A, triangle.B, triangle.C };
            foreach (var vertex in vertices)
            {
                positions.Add(new Point3D(boundary[vertex].X, y, boundary[vertex].Z));
                normals.Add(normal);
            }
            indices.Add(start);
            indices.Add(start + 1);
            indices.Add(start + 2);
        }
    }

    private static Point3D[] CreateSideCorners(
        (double X, double Z) start,
        (double X, double Z) end,
        double min_y,
        double max_y,
        int orientation) =>
        orientation > 0
            ?
            [
                new Point3D(start.X, min_y, start.Z),
                new Point3D(start.X, max_y, start.Z),
                new Point3D(end.X, max_y, end.Z),
                new Point3D(end.X, min_y, end.Z)
            ]
            :
            [
                new Point3D(start.X, min_y, start.Z),
                new Point3D(end.X, min_y, end.Z),
                new Point3D(end.X, max_y, end.Z),
                new Point3D(start.X, max_y, start.Z)
            ];

    private static IReadOnlyList<(double X, double Z)> GetBoundaryPoints(
        Scene3DBox box,
        double inset)
    {
        var width = Math.Max(0.001, box.Width - (inset * 2));
        var depth = Math.Max(0.001, box.Depth - (inset * 2));
        var min_x = box.CenterX - (box.Width / 2) + inset;
        var min_z = box.CenterZ - (box.Depth / 2) + inset;

        if (box.ShapeKind == SpaceShapeKind.Ellipse)
        {
            return Enumerable.Range(0, ellipse_segments)
                .Select(index =>
                {
                    var angle = (2 * Math.PI * index) / ellipse_segments;
                    return (
                        min_x + (width / 2) + ((width / 2) * Math.Cos(angle)),
                        min_z + (depth / 2) + ((depth / 2) * Math.Sin(angle)));
                })
                .ToList();
        }

        if (box.ShapeKind == SpaceShapeKind.Polygon)
        {
            var points = SpaceShape.Parse(box.ShapePoints);
            if (points.Count >= SpaceShape.minimum_points)
            {
                return points
                    .Select(point => (
                        min_x + ((double)point.X * width),
                        min_z + ((double)point.Y * depth)))
                    .ToList();
            }
        }

        return
        [
            (min_x, min_z),
            (min_x + width, min_z),
            (min_x + width, min_z + depth),
            (min_x, min_z + depth)
        ];
    }

    private static double CalculateSignedArea(IReadOnlyList<(double X, double Z)> points)
    {
        var area = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            var next = points[(index + 1) % points.Count];
            area += (points[index].X * next.Z) - (next.X * points[index].Z);
        }

        return area / 2;
    }

    private static IReadOnlyList<(int A, int B, int C)> Triangulate(
        IReadOnlyList<(double X, double Z)> points)
    {
        var remaining = Enumerable.Range(0, points.Count).ToList();
        var triangles = new List<(int A, int B, int C)>(Math.Max(1, points.Count - 2));
        var orientation = CalculateSignedArea(points) >= 0 ? 1 : -1;
        var removed_collinear_point = true;
        while (remaining.Count > 3 && removed_collinear_point)
        {
            removed_collinear_point = false;
            for (var index = 0; index < remaining.Count; index++)
            {
                var previous = remaining[(index + remaining.Count - 1) % remaining.Count];
                var current = remaining[index];
                var next = remaining[(index + 1) % remaining.Count];
                if (Math.Abs(Cross(points[previous], points[current], points[next])) > 1e-8)
                {
                    continue;
                }

                remaining.RemoveAt(index);
                removed_collinear_point = true;
                break;
            }
        }

        while (remaining.Count > 3)
        {
            var ear_found = false;
            for (var index = 0; index < remaining.Count; index++)
            {
                var previous = remaining[(index + remaining.Count - 1) % remaining.Count];
                var current = remaining[index];
                var next = remaining[(index + 1) % remaining.Count];
                if (Cross(points[previous], points[current], points[next]) * orientation <= 1e-8)
                {
                    continue;
                }

                if (remaining.Any(candidate =>
                        candidate != previous
                        && candidate != current
                        && candidate != next
                        && IsPointInTriangle(points[candidate], points[previous], points[current], points[next])))
                {
                    continue;
                }

                triangles.Add((previous, current, next));
                remaining.RemoveAt(index);
                ear_found = true;
                break;
            }

            if (!ear_found)
            {
                return [];
            }
        }

        if (remaining.Count == 3)
        {
            triangles.Add((remaining[0], remaining[1], remaining[2]));
        }

        return triangles;
    }

    private static double Cross(
        (double X, double Z) first,
        (double X, double Z) second,
        (double X, double Z) third) =>
        ((second.X - first.X) * (third.Z - first.Z))
        - ((second.Z - first.Z) * (third.X - first.X));

    private static bool IsPointInTriangle(
        (double X, double Z) point,
        (double X, double Z) first,
        (double X, double Z) second,
        (double X, double Z) third)
    {
        const double tolerance = 1e-8;
        var cross_one = Cross(first, second, point);
        var cross_two = Cross(second, third, point);
        var cross_three = Cross(third, first, point);
        return (cross_one > tolerance && cross_two > tolerance && cross_three > tolerance)
            || (cross_one < -tolerance && cross_two < -tolerance && cross_three < -tolerance);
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
        double center_z,
        double half_span)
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
        faces.Add(new Scene3DFace(
            model,
            outward_x,
            outward_z,
            rotated_x,
            rotated_z,
            half_span));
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

    /// <summary>
    /// Separación horizontal de las caras respecto del borde lógico: la base
    /// evita coincidir con espacios contiguos, el anidamiento deja cada hijo
    /// dentro de su contenedor y el desfase por identificador separa hermanos
    /// superpuestos. Se limita a una fracción del lado para no deformar cajas
    /// pequeñas. No afecta a la selección, las colisiones ni las medidas.
    /// </summary>
    public static double CalculateHorizontalInset(Scene3DBox box)
    {
        var inset = floor_contact_offset_centimeters
            + (Math.Max(0, box.NestingDepth) * nested_inset_step_centimeters)
            + CalculateSiblingInset(box.Id);
        return Math.Min(inset, Math.Min(box.Width, box.Depth) / 4);
    }

    /// <summary>
    /// Cuánto se baja la cara superior: un hijo a ras del borde superior de
    /// su contenedor o un hermano de la misma altura quedan por debajo y no
    /// compiten por el mismo plano.
    /// </summary>
    public static double CalculateTopInset(Scene3DBox box, double height)
    {
        if (box.IsFloor || box.Id == Guid.Empty || height <= 0)
        {
            return 0;
        }

        var inset = (Math.Max(0, box.NestingDepth) * nested_inset_step_centimeters)
            + CalculateSiblingInset(box.Id);
        return Math.Min(inset, height / 4);
    }

    private static double CalculateSiblingInset(Guid id)
    {
        if (id == Guid.Empty)
        {
            return 0;
        }

        // El último byte del Guid es aleatorio y estable para cada espacio.
        var variant = id.ToByteArray()[15] % sibling_inset_variants;
        return variant * sibling_inset_step_centimeters;
    }

    public static MeshGeometry3D CreateBoxMesh(Scene3DBox box)
    {
        var min_x = box.CenterX - (box.Width / 2);
        var max_x = box.CenterX + (box.Width / 2);
        var min_y = box.CenterY - (box.Height / 2);
        var max_y = box.CenterY + (box.Height / 2);
        var min_z = box.CenterZ - (box.Depth / 2);
        var max_z = box.CenterZ + (box.Depth / 2);
        if (!box.IsFloor && min_y <= room_floor_elevation_tolerance_centimeters)
        {
            min_y += floor_contact_offset_centimeters;
            max_y += floor_contact_offset_centimeters;
        }

        if (!box.IsFloor)
        {
            var visual_layer_offset = box.NestingDepth * floor_contact_offset_centimeters;
            min_y += visual_layer_offset;
            max_y += visual_layer_offset;
            max_y -= CalculateTopInset(box, max_y - min_y);
        }

        if (!box.IsFloor && box.Id != Guid.Empty)
        {
            var inset = CalculateHorizontalInset(box);
            min_x += inset;
            max_x -= inset;
            min_z += inset;
            max_z -= inset;
        }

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
