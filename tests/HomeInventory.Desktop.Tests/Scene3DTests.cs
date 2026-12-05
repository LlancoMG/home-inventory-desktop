using System.ComponentModel;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Desktop.Views;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DTests
{
    [Fact]
    public void Build_WithDirectChild_CreatesCenteredBoxRelativeToTheViewedSpace()
    {
        var root = CreateLayoutItem(
            name: "Casa",
            position_x: 1000,
            position_z: 2000,
            width: 800,
            depth: 600);
        var child = CreateLayoutItem(
            parent_id: root.Id,
            name: "Sala",
            position_x: 1100,
            position_y: 10,
            position_z: 2200,
            width: 300,
            height: 250,
            depth: 120,
            color: "#4466aa");

        var boxes = Scene3DSceneBuilder.Build([root, child], root.Id);
        var box = boxes.Single(candidate => !candidate.IsFloor);

        Assert.Equal(child.Id, box.Id);
        Assert.Equal("Sala", box.Name);
        Assert.Equal(250, box.CenterX);
        Assert.Equal(135, box.CenterY);
        Assert.Equal(260, box.CenterZ);
        Assert.Equal(300, box.Width);
        Assert.Equal(250, box.Height);
        Assert.Equal(120, box.Depth);
        Assert.Equal("#4466AA", box.Color);
        Assert.Equal(1, box.Opacity);
        Assert.False(box.IsFloor);
    }

    [Fact]
    public void Build_WithInvalidColor_UsesTheSuggestedColorOfTheType()
    {
        var root = CreateLayoutItem();
        var child = CreateLayoutItem(parent_id: root.Id, type: SpaceType.Box, color: "rojo");

        var box = Scene3DSceneBuilder.Build([root, child], root.Id)
            .Single(candidate => !candidate.IsFloor);

        Assert.Equal("#995577", box.Color);
    }

    [Fact]
    public void Build_WithNonPositiveSides_UsesTheMinimumVisibleSide()
    {
        var root = CreateLayoutItem(position_x: 500, position_z: 500);
        var child = CreateLayoutItem(
            parent_id: root.Id,
            position_x: 500,
            position_y: 0,
            position_z: 500,
            width: 0,
            height: -20,
            depth: 0);

        var box = Scene3DSceneBuilder.Build([root, child], root.Id)
            .Single(candidate => !candidate.IsFloor);

        Assert.Equal(Scene3DSceneBuilder.minimum_side_centimeters, box.Width);
        Assert.Equal(Scene3DSceneBuilder.minimum_side_centimeters, box.Height);
        Assert.Equal(Scene3DSceneBuilder.minimum_side_centimeters, box.Depth);
        Assert.Equal(Scene3DSceneBuilder.minimum_side_centimeters / 2, box.CenterX);
        Assert.Equal(Scene3DSceneBuilder.minimum_side_centimeters / 2, box.CenterY);
        Assert.Equal(Scene3DSceneBuilder.minimum_side_centimeters / 2, box.CenterZ);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(90, 90)]
    [InlineData(370, 10)]
    [InlineData(-90, 270)]
    [InlineData(720, 0)]
    public void NormalizeRotation_WrapsToZeroTo360(int rotation, int expected)
    {
        Assert.Equal(expected, Scene3DSceneBuilder.NormalizeRotation(rotation));
    }

    [Fact]
    public void Build_WithoutSpaces_ReturnsAnEmptyScene()
    {
        Assert.Empty(Scene3DSceneBuilder.Build([], Guid.NewGuid()));
    }

    [Fact]
    public void Build_WithoutTheViewedSpace_ReturnsAnEmptyScene()
    {
        var space = CreateLayoutItem();

        Assert.Empty(Scene3DSceneBuilder.Build([space], Guid.NewGuid()));
    }

    [Fact]
    public void Build_AddsTheFloorOfTheViewedSpace()
    {
        var root = CreateLayoutItem(
            name: "Casa",
            width: 800,
            height: 300,
            depth: 600,
            rotation_y_degrees: 90);

        var boxes = Scene3DSceneBuilder.Build([root], root.Id);
        var floor = Assert.Single(boxes);

        Assert.True(floor.IsFloor);
        Assert.Equal(Guid.Empty, floor.Id);
        Assert.Equal("Casa", floor.Name);
        Assert.Equal(400, floor.CenterX);
        Assert.Equal(-Scene3DSceneBuilder.floor_thickness_centimeters / 2, floor.CenterY);
        Assert.Equal(300, floor.CenterZ);
        Assert.Equal(800, floor.Width);
        Assert.Equal(Scene3DSceneBuilder.floor_thickness_centimeters, floor.Height);
        Assert.Equal(600, floor.Depth);
        Assert.Equal(90, floor.RotationYDegrees);
        Assert.Equal(Scene3DSceneBuilder.floor_color, floor.Color);
        Assert.Equal(1, floor.Opacity);
    }

    [Fact]
    public void Build_WithNestedDescendants_KeepsThemOpaqueAndIgnoresOtherSubtrees()
    {
        var root = CreateLayoutItem(name: "Casa");
        var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
        var grandchild = CreateLayoutItem(parent_id: child.Id, name: "Mueble");
        var great_grandchild = CreateLayoutItem(
            parent_id: grandchild.Id,
            name: "Caja",
            type: SpaceType.Box);
        var other_subtree = CreateLayoutItem(parent_id: Guid.NewGuid(), name: "Otra casa");

        var boxes = Scene3DSceneBuilder.Build(
            [root, child, grandchild, great_grandchild, other_subtree],
            root.Id);

        Assert.Equal(4, boxes.Count);
        Assert.Equal(1, boxes.Single(box => box.Id == child.Id).Opacity);
        Assert.Equal(1, boxes.Single(box => box.Id == grandchild.Id).Opacity);
        Assert.Equal(1, boxes.Single(box => box.Id == great_grandchild.Id).Opacity);
        Assert.True(boxes.Single(box => box.Id == child.Id).IsOpenContainer);
        Assert.True(boxes.Single(box => box.Id == grandchild.Id).IsOpenContainer);
        Assert.False(boxes.Single(box => box.Id == great_grandchild.Id).IsOpenContainer);
        Assert.DoesNotContain(boxes, box => box.Id == other_subtree.Id);
    }

    [Fact]
    public void Build_WithParentCycle_DoesNotIncludeCyclicSpaces()
    {
        var root = CreateLayoutItem(name: "Casa");
        var first = CreateLayoutItem(name: "Ciclo A");
        var second = CreateLayoutItem(parent_id: first.Id, name: "Ciclo B");
        first = first with { ParentId = second.Id };

        var boxes = Scene3DSceneBuilder.Build([root, first, second], root.Id);

        Assert.True(Assert.Single(boxes).IsFloor);
    }

    [Fact]
    public void BuildFallbackLayout_UsesTheLocalPositionsOfTheChildren()
    {
        var root = CreateSpace(name: "Casa", position_x: 1000, position_z: 2000, width: 800, depth: 600);
        var child = CreateSpace(
            name: "Sala",
            position_x: 50,
            position_y: 10,
            position_z: 70,
            width: 300,
            height: 250,
            depth: 120);

        var layout = Scene3DSceneBuilder.BuildFallbackLayout(root, [child]);
        var box = Scene3DSceneBuilder.Build(layout, root.Id)
            .Single(candidate => !candidate.IsFloor);

        Assert.Equal(2, layout.Count);
        Assert.Equal(root.Id, layout[0].Id);
        Assert.Equal(root.Id, layout[1].ParentId);
        Assert.Equal(200, box.CenterX);
        Assert.Equal(135, box.CenterY);
        Assert.Equal(130, box.CenterZ);
        Assert.Equal(1, box.Opacity);
    }

    [Fact]
    public void Camera_WithoutBoxes_UsesTheDefaultExtent()
    {
        var view = Scene3DCameraPlanner.Plan([]);

        Assert.Equal(new Point3D(0, 0, 0), view.Target);
        Assert.Equal(new Vector3D(0, 1, 0), view.UpDirection);
        Assert.Equal(
            Scene3DCameraPlanner.DistanceFor(Scene3DCameraPlanner.default_extent_centimeters),
            (view.Position - view.Target).Length,
            precision: 6);
    }

    [Fact]
    public void Camera_WithOneBox_TargetsItsCenter()
    {
        var box = CreateBox(center_x: 250, center_y: 125, center_z: 60);

        var view = Scene3DCameraPlanner.Plan([box]);

        Assert.Equal(new Point3D(250, 125, 60), view.Target);
        Assert.NotEqual(view.Target, view.Position);
        Assert.True(view.Position.Y > view.Target.Y);
    }

    [Fact]
    public void Camera_WithSeveralBoxes_TargetsTheBoundsCenter()
    {
        var left = CreateBox(center_x: 0, center_y: 50, center_z: 0);
        var right = CreateBox(center_x: 300, center_y: 50, center_z: 0);

        var view = Scene3DCameraPlanner.Plan([left, right]);

        Assert.Equal(new Point3D(150, 50, 0), view.Target);
    }

    [Fact]
    public void Camera_WithDifferentSizes_KeepsTheTargetAtTheCenter()
    {
        var small = CreateBox(center_x: 0, center_y: 50, center_z: 0, side: 20);
        var large = CreateBox(center_x: 0, center_y: 50, center_z: 0, side: 400);

        var small_distance = (Scene3DCameraPlanner.Plan([small]).Position - new Point3D(0, 50, 0)).Length;
        var large_distance = (Scene3DCameraPlanner.Plan([large]).Position - new Point3D(0, 50, 0)).Length;

        Assert.True(large_distance > small_distance);
    }

    [Fact]
    public void Camera_PlanFor_TargetsTheBoxAndUsesItsDiagonal()
    {
        var box = CreateBox(center_x: 100, center_y: 50, center_z: 200, side: 100);

        var view = Scene3DCameraPlanner.PlanFor(box);

        Assert.Equal(new Point3D(100, 50, 200), view.Target);
        Assert.Equal(new Vector3D(0, 1, 0), view.UpDirection);
        Assert.Equal(
            Scene3DCameraPlanner.DistanceFor(Math.Sqrt(3 * 100 * 100)),
            (view.Position - view.Target).Length,
            precision: 6);
    }

    [Fact]
    public void Camera_PlanFor_SmallBox_UsesTheMinimumExtent()
    {
        var box = CreateBox(center_x: 0, center_y: 0, center_z: 0, side: 5);

        var view = Scene3DCameraPlanner.PlanFor(box);

        Assert.Equal(
            Scene3DCameraPlanner.DistanceFor(Scene3DCameraPlanner.minimum_focus_extent_centimeters),
            (view.Position - view.Target).Length,
            precision: 6);
    }

    [Fact]
    public void Camera_Interpolate_ReturnsTheEndpointsAndTheMidpoint()
    {
        var from = Scene3DCameraPlanner.PlanFor(CreateBox(center_x: 0, center_y: 50, center_z: 0));
        var to = Scene3DCameraPlanner.PlanFor(CreateBox(center_x: 200, center_y: 50, center_z: 0));

        Assert.Equal(from, Scene3DCameraPlanner.Interpolate(from, to, 0));
        Assert.Equal(to, Scene3DCameraPlanner.Interpolate(from, to, 1));

        var middle = Scene3DCameraPlanner.Interpolate(from, to, 0.5);

        Assert.Equal(new Point3D(100, 50, 0), middle.Target);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void Camera_Interpolate_ClampsTheProgress(double progress)
    {
        var from = Scene3DCameraPlanner.PlanFor(CreateBox(center_x: 0, center_y: 50, center_z: 0));
        var to = Scene3DCameraPlanner.PlanFor(CreateBox(center_x: 200, center_y: 50, center_z: 0));

        var view = Scene3DCameraPlanner.Interpolate(from, to, progress);

        Assert.Equal(progress < 0 ? from : to, view);
    }

    [Fact]
    public void VisualBuilder_CreatesABoxWithTwentyFourVerticesAndThirtySixIndices()
    {
        var box = CreateBox(center_x: 100, center_y: 50, center_z: 200);

        var visual = Scene3DVisualBuilder.BuildVisual(box);

        Assert.Same(box, visual.Box);
        Assert.Same(visual.Model, visual.Visual.Content);
        var mesh = Assert.IsType<MeshGeometry3D>(visual.Model.Geometry);
        Assert.Equal(24, mesh.Positions.Count);
        Assert.Equal(24, mesh.Normals.Count);
        Assert.Equal(36, mesh.TriangleIndices.Count);
        Assert.Equal(
            Scene3DVisualBuilder.floor_contact_offset_centimeters,
            mesh.Positions.Min(point => point.Y));
        Assert.True(mesh.IsFrozen);
    }

    [Fact]
    public void SceneBuilder_WithARoomChild_MarksTheBoxAsOpenRoom()
    {
        var root = CreateLayoutItem(type: SpaceType.Home, name: "Casa");
        var room = CreateLayoutItem(parent_id: root.Id, type: SpaceType.Room, name: "Sala");
        var furniture = CreateLayoutItem(parent_id: root.Id, type: SpaceType.Furniture, name: "Mesa");
        var shelf = CreateLayoutItem(parent_id: furniture.Id, type: SpaceType.Shelf, name: "Estante");

        var boxes = Scene3DSceneBuilder.Build([root, room, furniture, shelf], root.Id);

        Assert.True(boxes.Single(box => box.Id == room.Id).IsRoom);
        Assert.False(boxes.Single(box => box.Id == furniture.Id).IsRoom);
        Assert.True(boxes.Single(box => box.Id == room.Id).IsOpenContainer);
        Assert.True(boxes.Single(box => box.Id == furniture.Id).IsOpenContainer);
        Assert.Equal(
            Scene3DSceneBuilder.furniture_container_opacity,
            boxes.Single(box => box.Id == furniture.Id).Opacity);
        Assert.Equal(1, boxes.Single(box => box.Id == room.Id).Opacity);
        Assert.False(boxes.Single(box => box.Id == shelf.Id).IsOpenContainer);
    }

    [Fact]
    public void VisualBuilder_ForARoom_CreatesFourSideFacesAndAFloorWithoutATop()
    {
        var box = CreateBox(center_x: 0, center_y: 60, center_z: 0) with
        {
            IsRoom = true,
            IsOpenContainer = true
        };

        var visual = Scene3DVisualBuilder.BuildVisual(box);

        Assert.Equal(5, visual.Models.Count);
        Assert.Equal(4, visual.Faces.Count);
        var group = Assert.IsType<Model3DGroup>(visual.Visual.Content);
        Assert.Equal(5, group.Children.Count);
        Assert.Equal(4, visual.Faces.Select(face => face.Model).Distinct().Count());
    }

    [Fact]
    public void VisualBuilder_ForARoomOnTheLevelFloor_KeepsItsFloorAboveTheLevelFloor()
    {
        var box = CreateBox(center_x: 0, center_y: 50, center_z: 0) with
        {
            IsRoom = true,
            IsOpenContainer = true
        };

        var visual = Scene3DVisualBuilder.BuildVisual(box);

        Assert.Equal(5, visual.Models.Count);
        Assert.Equal(4, visual.Faces.Count);
        var floor = Assert.IsType<GeometryModel3D>(
            Assert.IsType<Model3DGroup>(visual.Visual.Content).Children[4]);
        var mesh = Assert.IsType<MeshGeometry3D>(floor.Geometry);
        Assert.All(mesh.Positions, point => Assert.Equal(0.1, point.Y));
    }

    [Fact]
    public void VisualBuilder_ForFurnitureContainers_InsetsSideFacesToAvoidCoplanarSurfaces()
    {
        var box = CreateBox(center_x: 0, center_y: 50, center_z: 0) with
        {
            IsOpenContainer = true
        };

        var visual = Scene3DVisualBuilder.BuildVisual(box);
        var mesh_positions = visual.Models
            .Select(model => Assert.IsType<MeshGeometry3D>(model.Geometry).Positions);

        Assert.All(
            mesh_positions.SelectMany(positions => positions),
            point =>
            {
                Assert.InRange(point.X, -49.9, 49.9);
                Assert.InRange(point.Z, -49.9, 49.9);
            });
    }

    [Fact]
    public void VisualBuilder_ForRooms_InsetsSideFacesToAvoidCoplanarSurfaces()
    {
        var box = CreateBox(center_x: 0, center_y: 60, center_z: 0) with
        {
            IsRoom = true,
            IsOpenContainer = true
        };

        var visual = Scene3DVisualBuilder.BuildVisual(box);
        var mesh_positions = visual.Models
            .Select(model => Assert.IsType<MeshGeometry3D>(model.Geometry).Positions);

        // Dos habitaciones contiguas comparten el plano de su borde; sin esta
        // separación las caras serían coplanares y parpadearían al girar.
        Assert.All(
            mesh_positions.SelectMany(positions => positions),
            point =>
            {
                Assert.InRange(point.X, -49.9, 49.9);
                Assert.InRange(point.Z, -49.9, 49.9);
            });
    }

    [Fact]
    public void VisualBuilder_OffsetsNestedContainerFloorBelowTheContainedFurniture()
    {
        var container = CreateBox(center_x: 0, center_y: 50, center_z: 0) with
        {
            IsOpenContainer = true,
            NestingDepth = 1
        };
        var furniture = CreateBox(center_x: 0, center_y: 10, center_z: 0, side: 20) with
        {
            NestingDepth = 1
        };

        var container_floor = Assert.IsType<MeshGeometry3D>(
            Scene3DVisualBuilder.BuildVisual(container).Models[^1].Geometry);
        var furniture_mesh = Scene3DVisualBuilder.CreateBoxMesh(furniture);

        Assert.All(container_floor.Positions, point => Assert.Equal(0.1, point.Y));
        Assert.Contains(furniture_mesh.Positions, point => point.Y == 0.2);
    }

    [Fact]
    public void WallCulling_HidesTheRoomFaceTheCameraLooksAtFromOutside()
    {
        var box = CreateBox(center_x: 0, center_y: 50, center_z: 0) with
        {
            IsRoom = true,
            IsOpenContainer = true
        };
        var visual = Scene3DVisualBuilder.BuildVisual(box);
        var front = visual.Faces.Single(face => face.OutwardZ > 0.5);

        Assert.True(Scene3DWallCulling.ShouldHideFace(front, 0, 200));
        Assert.False(Scene3DWallCulling.ShouldHideFace(front, 0, -200));
    }

    [Fact]
    public void VisualBuilder_AppliesTheRotationAroundTheBoxCenter()
    {
        var box = CreateBox(center_x: 100, center_y: 50, center_z: 200, rotation_y_degrees: 45);

        var visual = Scene3DVisualBuilder.BuildVisual(box);

        var rotation = Assert.IsType<RotateTransform3D>(visual.Model.Transform);
        var axis = Assert.IsType<AxisAngleRotation3D>(rotation.Rotation);
        Assert.Equal(new Vector3D(0, 1, 0), axis.Axis);
        Assert.Equal(45, axis.Angle);
        Assert.Equal(100, rotation.CenterX);
        Assert.Equal(50, rotation.CenterY);
        Assert.Equal(200, rotation.CenterZ);
    }

    [Fact]
    public void VisualBuilder_WithoutSelection_UsesOnlyTheDiffuseMaterial()
    {
        var material = Assert.IsType<MaterialGroup>(
            Scene3DVisualBuilder.CreateMaterial("#4466AA", is_selected: false));

        var diffuse = Assert.IsType<DiffuseMaterial>(material.Children[0]);
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(diffuse.Brush);
        Assert.Equal(System.Windows.Media.Color.FromRgb(0x44, 0x66, 0xAA), brush.Color);
        Assert.Single(material.Children);
        Assert.True(material.IsFrozen);
    }

    [Fact]
    public void VisualBuilder_WithSelection_AddsTheEmissiveHighlight()
    {
        var material = Assert.IsType<MaterialGroup>(
            Scene3DVisualBuilder.CreateMaterial("#4466AA", is_selected: true));

        Assert.Equal(2, material.Children.Count);
        Assert.IsType<EmissiveMaterial>(material.Children[1]);
    }

    [Fact]
    public void VisualBuilder_WithInvalidColor_FallsBackToTheDefaultColor()
    {
        var material = Assert.IsType<MaterialGroup>(
            Scene3DVisualBuilder.CreateMaterial("rojo", is_selected: false));
        var diffuse = Assert.IsType<DiffuseMaterial>(material.Children[0]);
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(diffuse.Brush);

        Assert.Equal(System.Windows.Media.Color.FromRgb(0x4F, 0x8C, 0xFF), brush.Color);
    }

    [Fact]
    public void VisualBuilder_WithOpacity_SetsTheAlphaOfTheDiffuseColor()
    {
        var material = Assert.IsType<MaterialGroup>(
            Scene3DVisualBuilder.CreateMaterial("#4466AA", is_selected: false, opacity: 0.35));
        var diffuse = Assert.IsType<DiffuseMaterial>(material.Children[0]);
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(diffuse.Brush);

        Assert.Equal(89, brush.Color.A);
        Assert.Equal(System.Windows.Media.Color.FromArgb(89, 0x44, 0x66, 0xAA), brush.Color);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(2, 255)]
    public void VisualBuilder_WithOpacityOutOfRange_ClampsTheAlpha(double opacity, int expected_alpha)
    {
        var material = Assert.IsType<MaterialGroup>(
            Scene3DVisualBuilder.CreateMaterial("#4466AA", is_selected: false, opacity));
        var diffuse = Assert.IsType<DiffuseMaterial>(material.Children[0]);
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(diffuse.Brush);

        Assert.Equal(expected_alpha, brush.Color.A);
    }

    [Fact]
    public void VisualBuilder_WithSearchHighlight_AddsTheGoldenEmissiveHighlight()
    {
        var material = Assert.IsType<MaterialGroup>(
            Scene3DVisualBuilder.CreateMaterial(
                "#4466AA",
                is_selected: false,
                opacity: 1,
                is_search_result: true));

        Assert.Equal(2, material.Children.Count);
        var emissive = Assert.IsType<EmissiveMaterial>(material.Children[1]);
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(emissive.Brush);
        Assert.Equal(
            System.Windows.Media.Color.FromArgb(0x80, 0xFF, 0xD5, 0x4F),
            brush.Color);
    }

    [Fact]
    public void VisualBuilder_WithSelectionAndSearchHighlight_AddsBothEmissiveMaterials()
    {
        var material = Assert.IsType<MaterialGroup>(
            Scene3DVisualBuilder.CreateMaterial(
                "#4466AA",
                is_selected: true,
                opacity: 1,
                is_search_result: true));

        Assert.Equal(3, material.Children.Count);
    }

    [Fact]
    public void VisualBuilder_AppliesTheOpacityOfTheBox()
    {
        var box = CreateBox(center_x: 100, center_y: 50, center_z: 200, opacity: 0.35);

        var visual = Scene3DVisualBuilder.BuildVisual(box);

        var material = Assert.IsType<MaterialGroup>(visual.Model.Material);
        var diffuse = Assert.IsType<DiffuseMaterial>(material.Children[0]);
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(diffuse.Brush);
        Assert.Equal(89, brush.Color.A);
    }

    [Fact]
    public void PlacementCalculator_StopsAtAWallAndSlidesAlongIt()
    {
        var furniture = CreateBox(center_x: 0, center_y: 50, center_z: 30, side: 20);
        var wall = new Scene3DWallBox(
            new Scene3DBox(
                Guid.NewGuid(),
                "Pared",
                0,
                50,
                0,
                200,
                200,
                10,
                0,
                "#888888"),
            Guid.NewGuid(),
            0,
            1,
            IsDoor: false);

        var moved = Scene3DPlacementCalculator.ResolveMove(
            furniture,
            Scene3DTransformCalculator.Move(furniture, 20, 0, -60),
            [wall]);

        Assert.Equal(20, moved.CenterX, precision: 2);
        Assert.Equal(15.25, moved.CenterZ, precision: 2);
    }

    [Fact]
    public void PlacementCalculator_PreventsMovingDeeperIntoAWallButAllowsMovingOut()
    {
        var furniture = CreateBox(center_x: 0, center_y: 50, center_z: 14, side: 20);
        var wall = new Scene3DWallBox(
            new Scene3DBox(
                Guid.NewGuid(),
                "Pared",
                0,
                50,
                0,
                200,
                200,
                10,
                0,
                "#888888"),
            Guid.NewGuid(),
            0,
            1,
            IsDoor: false);

        var pushed_into_wall = Scene3DPlacementCalculator.ResolveMove(
            furniture,
            Scene3DTransformCalculator.Move(furniture, 0, 0, -20),
            [wall]);
        var moved_out = Scene3DPlacementCalculator.ResolveMove(
            furniture,
            Scene3DTransformCalculator.Move(furniture, 0, 0, 16),
            [wall]);

        Assert.Equal(14, pushed_into_wall.CenterZ, precision: 2);
        Assert.Equal(30, moved_out.CenterZ, precision: 2);
    }

    [Fact]
    public void PlacementCalculator_ClampsToTheFloorAndDoesNotTreatDoorLeavesAsWalls()
    {
        var furniture = CreateBox(center_x: 0, center_y: 50, center_z: 30, side: 20);
        var door = new Scene3DWallBox(
            new Scene3DBox(
                Guid.NewGuid(),
                "Puerta",
                0,
                50,
                0,
                200,
                200,
                10,
                0,
                "#888888"),
            Guid.NewGuid(),
            0,
            1,
            IsDoor: true);

        var moved = Scene3DPlacementCalculator.ResolveMove(
            furniture,
            Scene3DTransformCalculator.Move(furniture, 0, -80, -60),
            [door]);

        Assert.Equal(-30, moved.CenterZ, precision: 2);
        Assert.Equal(0, moved.CenterY - (moved.Height / 2), precision: 2);
    }

    [Fact]
    public void PlacementCalculator_VerticalMoveDoesNotSnapSmallElevationsBackToTheFloor()
    {
        var furniture = CreateBox(center_x: 0, center_y: 10, center_z: 30, side: 20);
        var requested = Scene3DTransformCalculator.Move(furniture, 0, 5, 0);

        var moved = Scene3DPlacementCalculator.ResolveMove(
            furniture,
            requested,
            [],
            floor_elevation_centimeters: 0,
            snap_to_floor: false);

        Assert.Equal(15, moved.CenterY, precision: 2);
        Assert.Equal(5, moved.CenterY - (moved.Height / 2), precision: 2);
    }

    [Fact]
    public void ViewModel_WithoutSpaces_HasNoSelectionAndShowsTheHint()
    {
        var view_model = new Scene3DViewModel([], Guid.NewGuid());

        Assert.Empty(view_model.Boxes);
        Assert.Null(view_model.SelectedId);
        Assert.Null(view_model.SelectedBox);
        Assert.False(view_model.HasSelection);
        Assert.Equal("Haz clic en una caja para seleccionarla.", view_model.SelectionText);
    }

    [Fact]
    public void ViewModel_Select_KnownId_UpdatesTheSelectionAndRaisesChanges()
    {
        var root = CreateLayoutItem(name: "Casa");
        var first = CreateLayoutItem(parent_id: root.Id, name: "Sala");
        var second = CreateLayoutItem(parent_id: root.Id, name: "Cocina");
        var view_model = new Scene3DViewModel([root, first, second], root.Id);
        var changed = new List<string?>();
        view_model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        view_model.Select(second.Id);

        Assert.Equal(second.Id, view_model.SelectedId);
        Assert.Equal("Cocina", view_model.SelectedBox?.Name);
        Assert.True(view_model.HasSelection);
        Assert.Equal("Cocina · 300 × 250 × 120 cm", view_model.SelectionText);
        Assert.Contains(nameof(Scene3DViewModel.SelectedId), changed);
        Assert.Contains(nameof(Scene3DViewModel.SelectedBox), changed);
        Assert.Contains(nameof(Scene3DViewModel.HasSelection), changed);
        Assert.Contains(nameof(Scene3DViewModel.SelectionText), changed);
    }

    [Fact]
    public void ViewModel_Editor_ResizesProportionallyAndKeepsTheFurnitureAboveTheFloor()
    {
        var room = CreateLayoutItem(type: SpaceType.Room);
        var furniture = CreateLayoutItem(
            parent_id: room.Id,
            type: SpaceType.Furniture,
            position_y: 0);
        var view_model = new Scene3DViewModel([room, furniture], room.Id);
        view_model.Select(furniture.Id);

        view_model.EditorWidthMillimeters = 6000;

        Assert.True(view_model.IsEditorVisible);
        Assert.Equal(6000, view_model.EditorWidthMillimeters);
        Assert.Equal(5000, view_model.EditorHeightMillimeters);
        Assert.Equal(2400, view_model.EditorDepthMillimeters);
        Assert.Equal(0, view_model.EditorDistanceFromFloorMillimeters);
        Assert.True(view_model.HasPendingEditorTransform);

        view_model.EditorDistanceFromFloorMillimeters = 300;
        Assert.Equal(300, view_model.EditorDistanceFromFloorMillimeters);
        view_model.EditorDistanceFromFloorMillimeters = -100;
        Assert.Equal(0, view_model.EditorDistanceFromFloorMillimeters);

        view_model.EditorRotationYDegrees = 450;
        Assert.Equal(90, view_model.EditorRotationYDegrees);

        view_model.MarkEditorTransformCommitted();
        Assert.False(view_model.HasPendingEditorTransform);
    }

    [Fact]
    public void ViewModel_Editor_CanScaleWithoutProportionsAndLockPosition()
    {
        var room = CreateLayoutItem(type: SpaceType.Room);
        var furniture = CreateLayoutItem(
            parent_id: room.Id,
            type: SpaceType.Furniture,
            position_y: 0);
        var view_model = new Scene3DViewModel([room, furniture], room.Id);
        view_model.Select(furniture.Id);
        view_model.MaintainProportions = false;

        view_model.EditorWidthMillimeters = 5000;

        Assert.Equal(5000, view_model.EditorWidthMillimeters);
        Assert.Equal(2500, view_model.EditorHeightMillimeters);
        Assert.Equal(1200, view_model.EditorDepthMillimeters);

        view_model.IsPositionLocked = true;
        view_model.EditorDistanceFromFloorMillimeters = 2500;

        Assert.False(view_model.CanMoveSelected);
        Assert.Equal(0, view_model.EditorDistanceFromFloorMillimeters);
        Assert.Equal(5000, view_model.EditorWidthMillimeters);
    }

    [Fact]
    public void ViewModel_Select_NestedDescendantDoesNotAdvertiseTransparency()
    {
        var root = CreateLayoutItem(name: "Casa");
        var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
        var grandchild = CreateLayoutItem(parent_id: child.Id, name: "Mueble");
        var view_model = new Scene3DViewModel([root, child, grandchild], root.Id);

        view_model.Select(grandchild.Id);

        Assert.Equal("Mueble · 300 × 250 × 120 cm", view_model.SelectionText);
    }

    [Fact]
    public void ViewModel_Select_TheFloor_IsIgnored()
    {
        var root = CreateLayoutItem();
        var view_model = new Scene3DViewModel([root], root.Id);

        view_model.Select(Guid.Empty);

        Assert.Null(view_model.SelectedId);
        Assert.False(view_model.HasSelection);
    }

    [Fact]
    public void ViewModel_Select_UnknownId_ClearsTheSelection()
    {
        var root = CreateLayoutItem();
        var child = CreateLayoutItem(parent_id: root.Id);
        var view_model = new Scene3DViewModel([root, child], root.Id);
        view_model.Select(child.Id);

        view_model.Select(Guid.NewGuid());

        Assert.Null(view_model.SelectedId);
        Assert.Null(view_model.SelectedBox);
        Assert.False(view_model.HasSelection);
    }

    [Fact]
    public void ViewModel_Select_Null_ClearsTheSelection()
    {
        var root = CreateLayoutItem();
        var child = CreateLayoutItem(parent_id: root.Id);
        var view_model = new Scene3DViewModel([root, child], root.Id);
        view_model.Select(child.Id);

        view_model.Select(null);

        Assert.Null(view_model.SelectedId);
        Assert.False(view_model.HasSelection);
    }

    [Fact]
    public void ViewModel_Select_TheSameId_DoesNotRaiseChangesAgain()
    {
        var root = CreateLayoutItem();
        var child = CreateLayoutItem(parent_id: root.Id);
        var view_model = new Scene3DViewModel([root, child], root.Id);
        view_model.Select(child.Id);
        var changes = 0;
        view_model.PropertyChanged += (_, _) => changes++;

        view_model.Select(child.Id);

        Assert.Equal(0, changes);
    }

    [Fact]
    public void ViewModel_WithHighlight_ExposesTheSearchResult()
    {
        var root = CreateLayoutItem(name: "Casa");
        var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");

        var view_model = new Scene3DViewModel([root, child], root.Id, child.Id);

        Assert.Equal(child.Id, view_model.HighlightedId);
        Assert.Equal("Sala", view_model.HighlightedBox?.Name);
        Assert.True(view_model.HasHighlight);
        Assert.Equal("Resultado de búsqueda: Sala", view_model.HighlightText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewModel_WithUnknownOrFloorHighlight_IgnoresIt(bool use_the_floor)
    {
        var root = CreateLayoutItem();
        var highlight_id = use_the_floor ? Guid.Empty : Guid.NewGuid();

        var view_model = new Scene3DViewModel([root], root.Id, highlight_id);

        Assert.Null(view_model.HighlightedId);
        Assert.Null(view_model.HighlightedBox);
        Assert.False(view_model.HasHighlight);
        Assert.Equal(string.Empty, view_model.HighlightText);
    }

    [Fact]
    public void ViewModel_FocusOn_KnownId_UpdatesTheCameraAndRaisesTheChange()
    {
        var root = CreateLayoutItem(name: "Casa");
        var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
        var view_model = new Scene3DViewModel([root, child], root.Id);
        var overview = view_model.Camera;
        var changed = 0;
        view_model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Scene3DViewModel.Camera))
            {
                changed++;
            }
        };
        var child_box = view_model.Boxes.Single(box => box.Id == child.Id);

        view_model.FocusOn(child.Id);

        Assert.Equal(
            new Point3D(child_box.CenterX, child_box.CenterY, child_box.CenterZ),
            view_model.Camera.Target);
        Assert.NotEqual(overview, view_model.Camera);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void ViewModel_FocusOn_UnknownOrNull_ReturnsToTheOverview()
    {
        var root = CreateLayoutItem();
        var child = CreateLayoutItem(parent_id: root.Id);
        var view_model = new Scene3DViewModel([root, child], root.Id);
        var overview = view_model.Camera;

        view_model.FocusOn(Guid.NewGuid());
        Assert.Equal(overview, view_model.Camera);

        view_model.FocusOn(child.Id);
        Assert.NotEqual(overview, view_model.Camera);

        view_model.FocusOn(null);
        Assert.Equal(overview, view_model.Camera);
    }

    [Fact]
    public void ViewModel_ResetCamera_ReturnsToTheOverview()
    {
        var root = CreateLayoutItem();
        var child = CreateLayoutItem(parent_id: root.Id);
        var view_model = new Scene3DViewModel([root, child], root.Id);
        var overview = view_model.Camera;
        view_model.FocusOn(child.Id);

        view_model.ResetCamera();

        Assert.Equal(overview, view_model.Camera);
    }

    [Fact]
    public void VisualBuilder_BuildsOneVisualPerBox()
    {
        var first = CreateBox(center_x: 0, center_y: 50, center_z: 0);
        var second = CreateBox(center_x: 300, center_y: 50, center_z: 0);

        var visuals = Scene3DVisualBuilder.Build([first, second]);

        Assert.Equal(2, visuals.Count);
        Assert.Same(first, visuals[0].Box);
        Assert.Same(second, visuals[1].Box);
    }

    [Fact]
    public void MarkerPlanner_WithoutBoxesOrCounts_ReturnsNoMarkers()
    {
        Assert.Empty(Scene3DItemMarkerPlanner.Build([], new Dictionary<Guid, int>()));

        var box = CreateBox(center_x: 0, center_y: 50, center_z: 0);

        Assert.Empty(Scene3DItemMarkerPlanner.Build([box], new Dictionary<Guid, int>()));
    }

    [Fact]
    public void MarkerPlanner_WithOneItem_CentersTheMarkerOverTheTopFace()
    {
        var box = CreateBox(center_x: 100, center_y: 50, center_z: 200);

        var marker = Assert.Single(
            Scene3DItemMarkerPlanner.Build([box], new Dictionary<Guid, int> { [box.Id] = 1 }));

        Assert.Equal(box.Id, marker.SpaceId);
        Assert.Equal(100, marker.CenterX);
        Assert.Equal(
            50 + (100 / 2.0)
                + Scene3DItemMarkerPlanner.marker_lift_centimeters
                + (Scene3DItemMarkerPlanner.marker_size_centimeters / 2),
            marker.CenterY);
        Assert.Equal(200, marker.CenterZ);
        Assert.Equal(Scene3DItemMarkerPlanner.marker_size_centimeters, marker.Size);
    }

    [Fact]
    public void MarkerPlanner_WithSeveralItems_DistributesThemInACenteredGrid()
    {
        var box = CreateBox(center_x: 0, center_y: 50, center_z: 0);

        var markers = Scene3DItemMarkerPlanner.Build(
            [box],
            new Dictionary<Guid, int> { [box.Id] = 4 });

        Assert.Equal(4, markers.Count);
        var spacing = Scene3DItemMarkerPlanner.marker_size_centimeters
            * Scene3DItemMarkerPlanner.marker_spacing_factor;
        var half = spacing / 2;
        Assert.Equal(-half, markers[0].CenterX, precision: 6);
        Assert.Equal(-half, markers[0].CenterZ, precision: 6);
        Assert.Equal(half, markers[1].CenterX, precision: 6);
        Assert.Equal(-half, markers[1].CenterZ, precision: 6);
        Assert.Equal(-half, markers[2].CenterX, precision: 6);
        Assert.Equal(half, markers[2].CenterZ, precision: 6);
        Assert.Equal(half, markers[3].CenterX, precision: 6);
        Assert.Equal(half, markers[3].CenterZ, precision: 6);
    }

    [Fact]
    public void MarkerPlanner_WithMoreThanTheMaximum_ClampsTheVisibleMarkers()
    {
        var box = CreateBox(center_x: 0, center_y: 50, center_z: 0);

        var markers = Scene3DItemMarkerPlanner.Build(
            [box],
            new Dictionary<Guid, int> { [box.Id] = 25 });

        Assert.Equal(Scene3DItemMarkerPlanner.maximum_markers_per_space, markers.Count);
    }

    [Fact]
    public void MarkerPlanner_WithRotation_RotatesTheGridWithTheBox()
    {
        var box = new Scene3DBox(
            Guid.NewGuid(),
            "Caja",
            0,
            50,
            0,
            100,
            100,
            100,
            90,
            "#4466AA");

        var markers = Scene3DItemMarkerPlanner.Build(
            [box],
            new Dictionary<Guid, int> { [box.Id] = 2 });

        var spacing = Scene3DItemMarkerPlanner.marker_size_centimeters
            * Scene3DItemMarkerPlanner.marker_spacing_factor;
        Assert.Equal(0, markers[0].CenterX, precision: 6);
        Assert.Equal(spacing / 2, markers[0].CenterZ, precision: 6);
        Assert.Equal(0, markers[1].CenterX, precision: 6);
        Assert.Equal(-spacing / 2, markers[1].CenterZ, precision: 6);
    }

    [Fact]
    public void MarkerPlanner_WithASmallBox_ClampsTheSpacingToTheBoxSize()
    {
        var box = new Scene3DBox(
            Guid.NewGuid(),
            "Caja",
            0,
            50,
            0,
            10,
            100,
            10,
            0,
            "#4466AA");

        var markers = Scene3DItemMarkerPlanner.Build(
            [box],
            new Dictionary<Guid, int> { [box.Id] = 4 });

        Assert.Equal(4, markers.Count);
        Assert.All(markers, marker => Assert.InRange(marker.CenterX, -2.5, 2.5));
        Assert.All(markers, marker => Assert.InRange(marker.CenterZ, -2.5, 2.5));
    }

    [Fact]
    public void MarkerPlanner_WithUnknownOrEmptySpaces_IgnoresThem()
    {
        var known = CreateBox(center_x: 0, center_y: 50, center_z: 0);
        var empty = CreateBox(center_x: 200, center_y: 50, center_z: 0);

        var markers = Scene3DItemMarkerPlanner.Build(
            [known, empty],
            new Dictionary<Guid, int>
            {
                [known.Id] = 1,
                [empty.Id] = 0,
                [Guid.NewGuid()] = 5
            });

        var marker = Assert.Single(markers);
        Assert.Equal(known.Id, marker.SpaceId);
    }

    [Fact]
    public void VisualBuilder_CreateMarkerVisual_BuildsAGoldenCube()
    {
        var marker = new Scene3DItemMarker(Guid.NewGuid(), 10, 20, 30, 4);

        var visual = Scene3DVisualBuilder.CreateMarkerVisual(marker);

        var model = Assert.IsType<GeometryModel3D>(visual.Content);
        var mesh = Assert.IsType<MeshGeometry3D>(model.Geometry);
        Assert.Equal(24, mesh.Positions.Count);
        Assert.Equal(36, mesh.TriangleIndices.Count);
        var material = Assert.IsType<MaterialGroup>(model.Material);
        Assert.Equal(2, material.Children.Count);
        var emissive = Assert.IsType<EmissiveMaterial>(material.Children[1]);
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(emissive.Brush);
        Assert.Equal(System.Windows.Media.Color.FromArgb(0x66, 0xFF, 0xE0, 0x80), brush.Color);
    }

    [Fact]
    public void ViewModel_WithoutCounts_HasNoMarkers()
    {
        var root = CreateLayoutItem();
        var child = CreateLayoutItem(parent_id: root.Id);

        var view_model = new Scene3DViewModel([root, child], root.Id);

        Assert.Empty(view_model.Markers);
        Assert.False(view_model.HasItemMarkers);
        Assert.Equal(0, view_model.ItemCountFor(child.Id));
    }

    [Fact]
    public void ViewModel_WithCounts_BuildsMarkersAndMapsTheViewedSpaceToTheFloor()
    {
        var root = CreateLayoutItem(name: "Casa");
        var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");

        var view_model = new Scene3DViewModel(
            [root, child],
            root.Id,
            item_counts: new Dictionary<Guid, int>
            {
                [root.Id] = 2,
                [child.Id] = 3,
                [Guid.NewGuid()] = 4
            });

        Assert.True(view_model.HasItemMarkers);
        Assert.Equal(2, view_model.ItemCountFor(Guid.Empty));
        Assert.Equal(3, view_model.ItemCountFor(child.Id));
        Assert.Equal(5, view_model.Markers.Count);
        Assert.Equal(2, view_model.Markers.Count(marker => marker.SpaceId == Guid.Empty));
        Assert.Equal(3, view_model.Markers.Count(marker => marker.SpaceId == child.Id));
    }

    [Fact]
    public void ViewModel_WithNegativeCounts_IgnoresThem()
    {
        var root = CreateLayoutItem();
        var child = CreateLayoutItem(parent_id: root.Id);

        var view_model = new Scene3DViewModel(
            [root, child],
            root.Id,
            item_counts: new Dictionary<Guid, int>
            {
                [root.Id] = -1,
                [child.Id] = 0
            });

        Assert.Empty(view_model.Markers);
        Assert.False(view_model.HasItemMarkers);
        Assert.Equal(0, view_model.ItemCountFor(Guid.Empty));
    }

    [Fact]
    public void ViewModel_SelectionText_AddsTheArticleCountOfTheSpace()
    {
        var root = CreateLayoutItem(name: "Casa");
        var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
        var view_model = new Scene3DViewModel(
            [root, child],
            root.Id,
            item_counts: new Dictionary<Guid, int> { [child.Id] = 4 });

        view_model.Select(child.Id);

        Assert.Equal("Sala · 300 × 250 × 120 cm · 4 artículo(s)", view_model.SelectionText);
    }

    [Fact]
    public void ViewModel_ShowItemMarkers_RaisesTheChange()
    {
        var root = CreateLayoutItem();
        var view_model = new Scene3DViewModel([root], root.Id);
        var changed = new List<string?>();
        view_model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        view_model.ShowItemMarkers = false;

        Assert.False(view_model.ShowItemMarkers);
        Assert.Contains(nameof(Scene3DViewModel.ShowItemMarkers), changed);

        view_model.ShowItemMarkers = false;

        Assert.Single(changed);
    }

    [Fact]
    public void Scene3DView_LoadWithCounts_BuildsAndTogglesTheMarkers()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem(name: "Casa", width: 800, depth: 600);
                var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
                var view = new Scene3DView();
                view.Load(
                    [root, child],
                    root.Id,
                    item_counts: new Dictionary<Guid, int> { [child.Id] = 2 });

                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                int CountVisuals() => viewport.Children
                    .OfType<ModelVisual3D>()
                    .Count(IsSceneBoxVisual);

                Assert.Equal(4, CountVisuals());
                Assert.Equal(2, view_model.Markers.Count);

                view_model.ShowItemMarkers = false;
                Assert.Equal(2, CountVisuals());

                view_model.ShowItemMarkers = true;
                Assert.Equal(4, CountVisuals());
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_Load_HidesTheNearRoomFacesAndKeepsTheFloor()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem(name: "Casa", width: 800, depth: 600);
                var room = CreateLayoutItem(parent_id: root.Id, name: "Sala");
                var view = new Scene3DView();
                view.Load([root, room], root.Id);

                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var room_visual = viewport.Children
                    .OfType<ModelVisual3D>()
                    .Where(IsSceneBoxVisual)
                    .ElementAt(1);
                var group = Assert.IsType<Model3DGroup>(room_visual.Content);
                var faces = group.Children.OfType<GeometryModel3D>().ToList();

                Assert.Equal(5, faces.Count);
                Assert.Contains(faces, face => face.Material is null);
                Assert.Contains(faces, face => face.Material is not null);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DWindow_BuildsTheBoxesAndHighlightsTheSelectedOne()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                // La ventana se crea sin System.Windows.Application: el XAML usa
                // recursos dinámicos para no depender de la aplicación global.
                var root = CreateLayoutItem(name: "Casa", width: 800, depth: 600);
                var window = new Scene3DWindow(
                    [root, CreateLayoutItem(parent_id: root.Id, name: "Sala")],
                    root.Id);
                try
                {
                    var scene_view = Assert.IsType<Scene3DView>(window.FindName("SceneView"));
                    var viewport = Assert.IsType<HelixViewport3D>(scene_view.FindName("Viewport"));
                    var view_model = Assert.IsType<Scene3DViewModel>(scene_view.DataContext);
                    var box_visuals = viewport.Children
                        .OfType<ModelVisual3D>()
                        .Where(IsSceneBoxVisual)
                        .ToList();

                    Assert.Equal(2, box_visuals.Count);
                    Assert.True(view_model.Boxes[0].IsFloor);
                    var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                    Assert.Equal(
                        Scene3DCameraPlanner.near_plane_centimeters,
                        camera.NearPlaneDistance);
                    Assert.Equal(
                        Scene3DCameraPlanner.far_plane_centimeters,
                        camera.FarPlaneDistance);

                    window.ResetView();

                    var child_box = view_model.Boxes.Single(box => !box.IsFloor);
                    var child_visual = box_visuals[1];
                    var group = Assert.IsType<Model3DGroup>(child_visual.Content);
                    var model = group.Children
                        .OfType<GeometryModel3D>()
                        .First(candidate => candidate.Material is not null);
                    view_model.Select(child_box.Id);
                    Assert.Equal(2, Assert.IsType<MaterialGroup>(model.Material).Children.Count);

                    view_model.Select(null);
                    Assert.Single(Assert.IsType<MaterialGroup>(model.Material).Children);
                }
                finally
                {
                    window.Close();
                }
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DWindow_WithSearchHighlight_AppliesTheHighlightAndFliesToTheSelection()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem(name: "Casa", width: 800, depth: 600);
                var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
                var window = new Scene3DWindow([root, child], root.Id, child.Id);
                try
                {
                    var scene_view = Assert.IsType<Scene3DView>(window.FindName("SceneView"));
                    var viewport = Assert.IsType<HelixViewport3D>(scene_view.FindName("Viewport"));
                    var view_model = Assert.IsType<Scene3DViewModel>(scene_view.DataContext);
                    var box_visuals = viewport.Children
                        .OfType<ModelVisual3D>()
                        .Where(IsSceneBoxVisual)
                        .ToList();

                    Assert.Equal(child.Id, view_model.HighlightedId);
                    var group = Assert.IsType<Model3DGroup>(box_visuals[1].Content);
                    var model = group.Children
                        .OfType<GeometryModel3D>()
                        .First(candidate => candidate.Material is not null);
                    Assert.Equal(2, Assert.IsType<MaterialGroup>(model.Material).Children.Count);

                    scene_view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    view_model.Select(child.Id);
                    window.FlyToSelection();

                    var focus_button = Assert.IsType<Button>(scene_view.FindName("FocusSelectionButton"));
                    focus_button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var reset_button = Assert.IsType<Button>(scene_view.FindName("ResetViewButton"));
                    reset_button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                    var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                    Assert.Equal(view_model.Camera.Target, camera.Position + camera.LookDirection);
                }
                finally
                {
                    window.Close();
                }
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_Load_ReplacesThePreviousScene()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem(name: "Casa", width: 800, depth: 600);
                var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
                var view = new Scene3DView();
                view.Load([root], root.Id);

                view.Load([root, child], root.Id, child.Id);

                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                var box_count = viewport.Children
                    .OfType<ModelVisual3D>()
                    .Count(IsSceneBoxVisual);

                Assert.Equal(2, box_count);
                Assert.Equal(child.Id, view_model.HighlightedId);

                view.ResetView();
                view.FlyToSelection();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_WithoutLoad_ResetsToAnEmptyScene()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var view = new Scene3DView();

                view.ResetView();
                view.FlyToSelection();

                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                Assert.IsType<PerspectiveCamera>(viewport.Camera);
                Assert.DoesNotContain(
                    viewport.Children.OfType<ModelVisual3D>(),
                    visual => IsSceneBoxVisual(visual));
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_WithoutHighlight_DoesNotFlyOnLoaded()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem(name: "Casa", width: 800, depth: 600);
                var view = new Scene3DView();
                view.Load([root], root.Id);

                view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                Assert.Equal(
                    view_model.Camera.Target,
                    camera.Position + camera.LookDirection);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_FlyToSelection_WithANonPerspectiveCamera_RebuildsIt()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem(name: "Casa", width: 800, depth: 600);
                var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
                var view = new Scene3DView();
                view.Load([root, child], root.Id);
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                view_model.Select(child.Id);
                viewport.Camera = new OrthographicCamera();

                view.FlyToSelection();

                var camera = Assert.IsType<PerspectiveCamera>(viewport.Camera);
                Assert.Equal(view_model.Camera.Target, camera.Position + camera.LookDirection);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_MouseClickWithoutABox_ClearsTheSelection()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem(name: "Casa", width: 800, depth: 600);
                var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
                var view = new Scene3DView();
                view.Load([root, child], root.Id);
                var viewport = Assert.IsType<HelixViewport3D>(view.FindName("Viewport"));
                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                view_model.Select(child.Id);

                viewport.RaiseEvent(new MouseButtonEventArgs(
                    Mouse.PrimaryDevice,
                    0,
                    MouseButton.Left)
                {
                    RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent
                });
                viewport.RaiseEvent(new MouseButtonEventArgs(
                    Mouse.PrimaryDevice,
                    0,
                    MouseButton.Left)
                {
                    RoutedEvent = UIElement.MouseLeftButtonUpEvent
                });

                Assert.Null(view_model.SelectedId);
                view.ResetView();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    [Fact]
    public void Scene3DView_Load_PreselectsTheSharedSpaceWithoutRaisingTheEvent()
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var root = CreateLayoutItem(name: "Casa", width: 800, depth: 600);
                var child = CreateLayoutItem(parent_id: root.Id, name: "Sala");
                var view = new Scene3DView();
                var selected_ids = new List<Guid?>();
                view.SpaceSelected += selected_ids.Add;

                view.Load([root, child], root.Id, selected_space_id: child.Id);

                var view_model = Assert.IsType<Scene3DViewModel>(view.DataContext);
                Assert.Equal(child.Id, view_model.SelectedId);
                Assert.Empty(selected_ids);

                view.SelectSpace(null);

                Assert.Null(view_model.SelectedId);
                Assert.Empty(selected_ids);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
    }

    private static SpaceLayoutItemDto CreateLayoutItem(
        Guid? id = null,
        Guid? parent_id = null,
        string name = "Sala",
        SpaceType type = SpaceType.Room,
        decimal position_x = 100,
        decimal position_y = 0,
        decimal position_z = 200,
        decimal width = 300,
        decimal height = 250,
        decimal depth = 120,
        decimal rotation_y_degrees = 0,
        string color = "#4466AA") =>
        new(
            id ?? Guid.NewGuid(),
            parent_id,
            type,
            name,
            color,
            position_x,
            position_y,
            position_z,
            width,
            height,
            depth,
            rotation_y_degrees);

    private static SpaceDto CreateSpace(
        Guid? id = null,
        Guid? parent_id = null,
        string name = "Sala",
        SpaceType type = SpaceType.Room,
        decimal position_x = 100,
        decimal position_y = 0,
        decimal position_z = 200,
        decimal width = 300,
        decimal height = 250,
        decimal depth = 120,
        decimal rotation_y_degrees = 0,
        string color = "#4466AA") =>
        new(
            id ?? Guid.NewGuid(),
            parent_id,
            type,
            name,
            string.Empty,
            position_x,
            position_y,
            position_z,
            width,
            height,
            depth,
            rotation_y_degrees,
            color,
            0,
            1);

    /// <summary>
    /// Una caja de la escena es un modelo suelto o el grupo de caras de una
    /// habitación abierta. Las luces de Helix también son grupos, por eso se
    /// exige que contengan al menos una malla.
    /// </summary>
    private static bool IsSceneBoxVisual(ModelVisual3D visual) =>
        visual.Content is GeometryModel3D
        || (visual.Content is Model3DGroup group
            && group.Children.OfType<GeometryModel3D>().Any());

    private static Scene3DBox CreateBox(
        double center_x,
        double center_y,
        double center_z,
        double side = 100,
        double rotation_y_degrees = 0,
        double opacity = 1) =>
        new(
            Guid.NewGuid(),
            "Caja",
            center_x,
            center_y,
            center_z,
            side,
            side,
            side,
            rotation_y_degrees,
            "#4466AA",
            opacity);
}
