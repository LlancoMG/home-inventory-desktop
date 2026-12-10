using System.Windows.Media.Media3D;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.Services;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Pruebas de las separaciones que evitan el parpadeo (z-fighting) cuando un
/// mueble está dentro de otro o dos muebles se superponen.
/// </summary>
public sealed class Scene3DDepthSeparationTests
{
    [Fact]
    public void CreateBoxMesh_ChildFlushWithItsContainer_KeepsEveryFaceInsideTheParent()
    {
        var parent = CreateBox(Guid.NewGuid(), nesting_depth: 1);
        var child = CreateBox(Guid.NewGuid(), nesting_depth: 2);

        var parent_mesh = Scene3DVisualBuilder.CreateBoxMesh(parent);
        var child_mesh = Scene3DVisualBuilder.CreateBoxMesh(child);

        var parent_bounds = GetBounds(parent_mesh);
        var child_bounds = GetBounds(child_mesh);
        Assert.True(child_bounds.MinX > parent_bounds.MinX + 0.1);
        Assert.True(child_bounds.MaxX < parent_bounds.MaxX - 0.1);
        Assert.True(child_bounds.MinZ > parent_bounds.MinZ + 0.1);
        Assert.True(child_bounds.MaxZ < parent_bounds.MaxZ - 0.1);
        Assert.True(child_bounds.MaxY < parent_bounds.MaxY);
    }

    [Fact]
    public void CreateBoxMesh_SiblingsWithTheSameMeasures_DoNotShareTheirFaces()
    {
        var first = CreateBox(CreateIdEndingWith(0), nesting_depth: 1);
        var second = CreateBox(CreateIdEndingWith(3), nesting_depth: 1);

        var first_bounds = GetBounds(Scene3DVisualBuilder.CreateBoxMesh(first));
        var second_bounds = GetBounds(Scene3DVisualBuilder.CreateBoxMesh(second));

        Assert.NotEqual(first_bounds.MinX, second_bounds.MinX);
        Assert.NotEqual(first_bounds.MaxY, second_bounds.MaxY);
    }

    [Fact]
    public void CalculateHorizontalInset_ForASmallBox_NeverExceedsAQuarterOfItsSide()
    {
        var box = CreateBox(Guid.NewGuid(), nesting_depth: 10, side: 2);

        var inset = Scene3DVisualBuilder.CalculateHorizontalInset(box);

        Assert.True(inset <= 0.5);
    }

    [Fact]
    public void CalculateTopInset_ForTheFloor_IsZero()
    {
        var floor = CreateBox(Guid.NewGuid(), nesting_depth: 0) with { IsFloor = true };

        Assert.Equal(0, Scene3DVisualBuilder.CalculateTopInset(floor, 100));
    }

    [Fact]
    public void OrderTranslucentForDrawing_ReturnsOnlyTranslucentBoxesFromInnerToOuter()
    {
        var outer = CreateBox(Guid.NewGuid(), nesting_depth: 1) with { Opacity = 0.35 };
        var inner = CreateBox(Guid.NewGuid(), nesting_depth: 2) with { Opacity = 0.35 };
        var opaque = CreateBox(Guid.NewGuid(), nesting_depth: 3);

        var ordered = Scene3DVisualBuilder.OrderTranslucentForDrawing(
            [outer, opaque, inner],
            box => box);

        Assert.Equal([inner, outer], ordered);
    }

    [Fact]
    public void CameraPlanes_KeepEnoughDepthPrecisionForMillimetricSeparations()
    {
        Assert.True(Scene3DCameraPlanner.near_plane_centimeters >= 10);
        Assert.True(Scene3DCameraPlanner.far_plane_centimeters <= 50_000);
    }

    [Fact]
    public void LoadAppIcon_ReturnsTheEmbeddedApplicationIcon()
    {
        using var resource = typeof(TrayIconService).Assembly
            .GetManifestResourceStream("HomeInventory.Desktop.AppIcon.ico");
        using var icon = TrayIconService.LoadAppIcon();

        Assert.NotNull(resource);
        Assert.True(icon.Width > 0);
    }

    private static Scene3DBox CreateBox(Guid id, int nesting_depth, double side = 100) =>
        new(
            id,
            "Mueble",
            0,
            side / 2,
            0,
            side,
            side,
            side,
            0,
            "#4F8CFF",
            NestingDepth: nesting_depth);

    private static Guid CreateIdEndingWith(byte last_byte)
    {
        var bytes = Guid.NewGuid().ToByteArray();
        bytes[15] = last_byte;
        return new Guid(bytes);
    }

    private static (double MinX, double MaxX, double MaxY, double MinZ, double MaxZ) GetBounds(
        MeshGeometry3D mesh) =>
        (mesh.Positions.Min(point => point.X),
            mesh.Positions.Max(point => point.X),
            mesh.Positions.Max(point => point.Y),
            mesh.Positions.Min(point => point.Z),
            mesh.Positions.Max(point => point.Z));
}
