using System.Windows.Media.Media3D;

namespace HomeInventory.Desktop.Presentation;

/// <summary>
/// Sombras de contacto de la escena 3D (T-12.12): un rectángulo oscuro y
/// translúcido apoyado en el piso bajo cada mueble, para que no parezca que
/// flota. Todas van en una sola malla congelada, sin luces ni efectos extra,
/// así el costo es el mismo que dibujar un único objeto plano.
/// </summary>
public static class Scene3DContactShadows
{
    /// <summary>Lo que la sombra sobresale del mueble por cada lado.</summary>
    public const double spread_centimeters = 4;

    /// <summary>Altura sobre el piso: evita el parpadeo de dos caras en el mismo plano.</summary>
    public const double lift_centimeters = 0.3;

    /// <summary>Un mueble se considera apoyado si su base está a menos de esto del piso.</summary>
    public const double floor_tolerance_centimeters = 1;

    /// <summary>Muebles que proyectan sombra: apoyados en el piso y sin un contenedor que ya la proyecte.</summary>
    public static IReadOnlyList<Scene3DBox> SelectCasters(IReadOnlyList<Scene3DBox> boxes)
    {
        var candidates = boxes
            .Where(box => !box.IsFloor
                && !box.IsRoom
                && box.CenterY - (box.Height / 2) <= floor_tolerance_centimeters)
            .ToList();
        var candidate_ids = candidates.Select(box => box.Id).ToHashSet();
        return candidates
            .Where(box => box.ParentId is not Guid parent_id || !candidate_ids.Contains(parent_id))
            .ToList();
    }

    /// <summary>Malla con un rectángulo por mueble, girado igual que el mueble.</summary>
    public static MeshGeometry3D Build(IReadOnlyList<Scene3DBox> boxes)
    {
        var positions = new Point3DCollection();
        var normals = new Vector3DCollection();
        var indices = new System.Windows.Media.Int32Collection();
        foreach (var box in SelectCasters(boxes))
        {
            var half_width = (box.Width / 2) + spread_centimeters;
            var half_depth = (box.Depth / 2) + spread_centimeters;
            var rotation = new RotateTransform3D(
                new AxisAngleRotation3D(new Vector3D(0, 1, 0), box.RotationYDegrees),
                new Point3D(box.CenterX, lift_centimeters, box.CenterZ));
            var first = positions.Count;
            foreach (var (x, z) in new[]
                     {
                         (-half_width, -half_depth),
                         (half_width, -half_depth),
                         (half_width, half_depth),
                         (-half_width, half_depth)
                     })
            {
                positions.Add(rotation.Transform(new Point3D(box.CenterX + x, lift_centimeters, box.CenterZ + z)));
                normals.Add(new Vector3D(0, 1, 0));
            }

            // Dos triángulos mirando hacia arriba.
            indices.Add(first);
            indices.Add(first + 2);
            indices.Add(first + 1);
            indices.Add(first);
            indices.Add(first + 3);
            indices.Add(first + 2);
        }

        var mesh = new MeshGeometry3D
        {
            Positions = positions,
            Normals = normals,
            TriangleIndices = indices
        };
        mesh.Freeze();
        return mesh;
    }
}
