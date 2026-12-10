using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Pruebas del editor 3D: campos numéricos, selección de sub muebles en dos
/// clics, asas de redimensión por eje y acciones del menú contextual.
/// </summary>
public sealed class Scene3DEditingTests
{
    [Theory]
    [InlineData("0", true)]
    [InlineData("1500", true)]
    [InlineData("a", false)]
    [InlineData("1,5", false)]
    [InlineData("1.500", false)]
    [InlineData("-", false)]
    [InlineData(" ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void NumericInputFilter_IsAllowedInput_OnlyAcceptsDigits(string? text, bool expected) =>
        Assert.Equal(expected, NumericInputFilter.IsAllowedInput(text));

    [Theory]
    [InlineData("", true)]
    [InlineData("123456", true)]
    [InlineData("1234567", false)]
    [InlineData("12a", false)]
    public void NumericInputFilter_IsAllowedText_LimitsLengthAndCharacters(string text, bool expected) =>
        Assert.Equal(expected, NumericInputFilter.IsAllowedText(text));

    [Fact]
    public void NumericInputFilter_TryParse_ReadsIntegersAndRejectsEmptyText()
    {
        Assert.True(NumericInputFilter.TryParse(" 1500 ", out var value));
        Assert.Equal(1500, value);
        Assert.False(NumericInputFilter.TryParse("", out _));
        Assert.False(NumericInputFilter.TryParse("12x", out _));
        Assert.False(NumericInputFilter.TryParse(null, out _));
    }

    [Fact]
    public void SelectionResolver_FirstClickSelectsTheMainFurniture()
    {
        var (room, furniture, shelf, _) = CreateHierarchy();
        var boxes = Index(room, furniture, shelf);

        var selected = Scene3DSelectionResolver.Resolve([furniture, shelf, room], boxes, current_selection: null);

        Assert.Equal(furniture.Id, selected);
    }

    [Fact]
    public void SelectionResolver_SecondClickSelectsTheSubFurnitureUnderTheMouse()
    {
        var (room, furniture, shelf, _) = CreateHierarchy();
        var boxes = Index(room, furniture, shelf);

        var selected = Scene3DSelectionResolver.Resolve([furniture, shelf, room], boxes, furniture.Id);

        Assert.Equal(shelf.Id, selected);
    }

    [Fact]
    public void SelectionResolver_AtTheDeepestLevel_KeepsTheSelection()
    {
        var (room, furniture, shelf, _) = CreateHierarchy();
        var boxes = Index(room, furniture, shelf);

        var selected = Scene3DSelectionResolver.Resolve([furniture, shelf], boxes, shelf.Id);

        Assert.Equal(shelf.Id, selected);
    }

    [Fact]
    public void SelectionResolver_FromASubFurniture_SelectsItsSiblingDirectly()
    {
        var (room, furniture, shelf, sibling) = CreateHierarchy();
        var boxes = Index(room, furniture, shelf, sibling);

        var selected = Scene3DSelectionResolver.Resolve([furniture, sibling], boxes, shelf.Id);

        Assert.Equal(sibling.Id, selected);
    }

    [Fact]
    public void SelectionResolver_FromASubFurniture_ClickOnTheContainerOnlyGoesBackToIt()
    {
        var (room, furniture, shelf, _) = CreateHierarchy();
        var boxes = Index(room, furniture, shelf);

        var selected = Scene3DSelectionResolver.Resolve([furniture, room], boxes, shelf.Id);

        Assert.Equal(furniture.Id, selected);
    }

    [Fact]
    public void SelectionResolver_ClickOnAnotherFurniture_SelectsItsMainPiece()
    {
        var (room, furniture, shelf, _) = CreateHierarchy();
        var other = CreateBox("Mesa", room.Id);
        var boxes = Index(room, furniture, shelf, other);

        var selected = Scene3DSelectionResolver.Resolve([other, room], boxes, shelf.Id);

        Assert.Equal(other.Id, selected);
    }

    [Fact]
    public void SelectionResolver_OnlyTheRoom_SelectsTheRoomAndEmptyHitsClearTheSelection()
    {
        var (room, furniture, _, _) = CreateHierarchy();
        var boxes = Index(room, furniture);

        Assert.Equal(room.Id, Scene3DSelectionResolver.Resolve([room], boxes, null));
        Assert.Null(Scene3DSelectionResolver.Resolve([], boxes, furniture.Id));
    }

    [Fact]
    public void SelectionResolver_ContextTarget_KeepsTheCurrentSelectionUnderTheMouse()
    {
        var (room, furniture, shelf, _) = CreateHierarchy();
        var boxes = Index(room, furniture, shelf);

        Assert.Equal(
            shelf.Id,
            Scene3DSelectionResolver.ResolveContextTarget([furniture, shelf], boxes, shelf.Id));
        Assert.Equal(
            furniture.Id,
            Scene3DSelectionResolver.ResolveContextTarget([furniture, shelf], boxes, furniture.Id));
        Assert.Equal(
            furniture.Id,
            Scene3DSelectionResolver.ResolveContextTarget([furniture, shelf], boxes, null));
    }

    [Fact]
    public void ResizeCalculator_PlanHandles_UsesTheFaceThatLooksAtTheCamera()
    {
        var box = CreateBox("Mueble", null) with { CenterX = 0, CenterY = 50, CenterZ = 0 };

        var front = Scene3DResizeCalculator.PlanHandles(box, 0, 60, 500);
        var side = Scene3DResizeCalculator.PlanHandles(box, -500, 60, 0);
        var top = Scene3DResizeCalculator.PlanHandles(box, 0, 900, 1);

        Assert.Equal(4, front.Count);
        Assert.All(front, handle => Assert.Equal(1, handle.SignZ));
        Assert.All(front, handle => Assert.Equal(box.Depth / 2, handle.PositionZ, precision: 6));
        Assert.All(side, handle => Assert.Equal(-1, handle.SignX));
        Assert.All(top, handle => Assert.Equal(1, handle.SignY));
        Assert.Equal(4, front.Select(handle => (handle.SignX, handle.SignY)).Distinct().Count());
    }

    [Fact]
    public void ResizeCalculator_CornerPosition_FollowsTheRotation()
    {
        var box = CreateBox("Mueble", null) with { CenterX = 0, CenterZ = 0, Width = 100, Depth = 40, RotationYDegrees = 90 };

        var (x, _, z) = Scene3DResizeCalculator.CornerPosition(box, 1, 1, 0);

        // Un giro de 90° lleva el eje X local hacia -Z.
        Assert.Equal(0, x, precision: 6);
        Assert.Equal(-50, z, precision: 6);
    }

    [Fact]
    public void ResizeCalculator_ChooseAxis_LocksTheAxisClosestToTheDrag()
    {
        var axes = new Dictionary<Scene3DAxis, (double X, double Y)>
        {
            [Scene3DAxis.Width] = (2, 0),
            [Scene3DAxis.Height] = (0, -2),
            [Scene3DAxis.Depth] = (1, 1)
        };

        Assert.Equal(Scene3DAxis.Height, Scene3DResizeCalculator.ChooseAxis(3, 40, axes));
        Assert.Equal(Scene3DAxis.Width, Scene3DResizeCalculator.ChooseAxis(-40, 6, axes));
        Assert.Equal(Scene3DAxis.Depth, Scene3DResizeCalculator.ChooseAxis(30, 30, axes));
        Assert.Null(Scene3DResizeCalculator.ChooseAxis(0, 0, axes));
        Assert.Null(Scene3DResizeCalculator.ChooseAxis(5, 5, new Dictionary<Scene3DAxis, (double X, double Y)>
        {
            [Scene3DAxis.Width] = (0, 0)
        }));
    }

    [Fact]
    public void ResizeCalculator_DragDistance_ProjectsTheMouseOnTheAxis()
    {
        Assert.Equal(10, Scene3DResizeCalculator.DragDistance(20, 7, (2, 0)), precision: 6);
        Assert.Equal(-5, Scene3DResizeCalculator.DragDistance(0, 10, (0, -2)), precision: 6);
        Assert.Equal(0, Scene3DResizeCalculator.DragDistance(10, 10, (0, 0)));
    }

    [Fact]
    public void ResizeCalculator_DraggingTheTopDown_OnlyChangesTheHeightAndKeepsTheBase()
    {
        var box = CreateBox("Mueble", null) with { CenterY = 50, Height = 100 };
        var grip = new Scene3DResizeGrip(box.Id, 1, 1, 1, 0, 100, 0);

        var resized = Scene3DResizeCalculator.Resize(box, grip, Scene3DAxis.Height, -30, keep_proportions: false);

        Assert.Equal(70, resized.Height, precision: 6);
        Assert.Equal(0, resized.CenterY - (resized.Height / 2), precision: 6);
        Assert.Equal(box.Width, resized.Width);
        Assert.Equal(box.Depth, resized.Depth);
        Assert.Equal(box.CenterX, resized.CenterX);
        Assert.Equal(box.CenterZ, resized.CenterZ);
    }

    [Fact]
    public void ResizeCalculator_DraggingABottomCorner_NeverGoesBelowTheFloor()
    {
        var box = CreateBox("Mueble", null) with { CenterY = 60, Height = 100 };
        var grip = new Scene3DResizeGrip(box.Id, 1, -1, 1, 0, 10, 0);

        var resized = Scene3DResizeCalculator.Resize(box, grip, Scene3DAxis.Height, -500, keep_proportions: false);

        Assert.Equal(0, resized.CenterY - (resized.Height / 2), precision: 6);
        Assert.Equal(110, resized.CenterY + (resized.Height / 2), precision: 6);
    }

    [Fact]
    public void ResizeCalculator_DraggingTheLeftSide_KeepsTheRightSideFixed()
    {
        var box = CreateBox("Mueble", null) with { CenterX = 0, Width = 100 };
        var grip = new Scene3DResizeGrip(box.Id, -1, 1, 1, -50, 0, 0);

        var resized = Scene3DResizeCalculator.Resize(box, grip, Scene3DAxis.Width, -20, keep_proportions: false);

        Assert.Equal(120, resized.Width, precision: 6);
        Assert.Equal(50, resized.CenterX + (resized.Width / 2), precision: 6);
        Assert.Equal(box.Height, resized.Height);
    }

    [Fact]
    public void ResizeCalculator_WithProportions_ScalesEveryDimension()
    {
        var box = CreateBox("Mueble", null) with { CenterY = 50, Width = 100, Height = 100, Depth = 50 };
        var grip = new Scene3DResizeGrip(box.Id, 1, 1, 1, 50, 100, 25);

        var resized = Scene3DResizeCalculator.Resize(box, grip, Scene3DAxis.Width, 100, keep_proportions: true);

        Assert.Equal(200, resized.Width, precision: 6);
        Assert.Equal(200, resized.Height, precision: 6);
        Assert.Equal(100, resized.Depth, precision: 6);
        Assert.Equal(0, resized.CenterY - (resized.Height / 2), precision: 6);
    }

    [Fact]
    public void ResizeCalculator_WithProportionsFromTheBottom_StopsAtTheFloor()
    {
        var box = CreateBox("Mueble", null) with { CenterY = 60, Width = 100, Height = 100, Depth = 100 };
        var grip = new Scene3DResizeGrip(box.Id, 1, -1, 1, 50, 10, 50);

        var resized = Scene3DResizeCalculator.Resize(box, grip, Scene3DAxis.Width, 500, keep_proportions: true);

        Assert.Equal(110, resized.Height, precision: 6);
        Assert.Equal(0, resized.CenterY - (resized.Height / 2), precision: 6);
    }

    [Fact]
    public void ResizeCalculator_NeverGoesBelowTheMinimumSide()
    {
        var box = CreateBox("Mueble", null);
        var grip = new Scene3DResizeGrip(box.Id, 1, 1, 1, 0, 0, 0);

        var resized = Scene3DResizeCalculator.Resize(box, grip, Scene3DAxis.Depth, -1000, keep_proportions: false);

        Assert.Equal(Scene3DSceneBuilder.minimum_side_centimeters, resized.Depth, precision: 6);
        Assert.Equal(Scene3DSceneBuilder.minimum_side_centimeters, Scene3DResizeCalculator.SizeFor(resized, Scene3DAxis.Depth));
    }

    [Fact]
    public void ResizeCalculator_AxisDirection_MatchesTheRotation()
    {
        var box = CreateBox("Mueble", null) with { RotationYDegrees = 90 };

        var width = Scene3DResizeCalculator.AxisDirection(box, Scene3DAxis.Width);
        var depth = Scene3DResizeCalculator.AxisDirection(box, Scene3DAxis.Depth);
        var height = Scene3DResizeCalculator.AxisDirection(box, Scene3DAxis.Height);

        Assert.Equal(-1, width.Z, precision: 6);
        Assert.Equal(1, depth.X, precision: 6);
        Assert.Equal(1, height.Y, precision: 6);
    }

    [Fact]
    public async Task DuplicateSpaceAsync_AsksForANameAndSelectsTheCopy()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        await context.CreateShelfAsync(furniture_id, "Estante");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);
        context.Dialogs.TextPrompts.Enqueue("Alacena 2");

        var copy_id = await view_model.DuplicateSpaceAsync(furniture_id);

        Assert.NotNull(copy_id);
        var request = Assert.Single(context.Dialogs.TextPromptRequests);
        Assert.Equal("Alacena (copia)", request.InitialValue);
        Assert.Equal(copy_id, view_model.Scene3DSelectedSpaceId);
        var layout = await context.Service.GetSpaceLayoutAsync(home_id);
        var copy = Assert.Single(layout.Value!, item => item.Id == copy_id);
        Assert.Equal("Alacena 2", copy.Name);
        Assert.Contains(layout.Value!, item => item.ParentId == copy_id && item.Name == "Estante");
        Assert.Contains("copia", view_model.StatusMessage);
        Assert.Empty(context.Dialogs.Errors);
    }

    [Fact]
    public async Task DuplicateSpaceAsync_CancelledOrHome_DoesNothing()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        context.Dialogs.TextPrompts.Enqueue(null);

        Assert.Null(await view_model.DuplicateSpaceAsync(room_id));
        Assert.Null(await view_model.DuplicateSpaceAsync(home_id));
        Assert.Null(await view_model.DuplicateSpaceAsync(Guid.NewGuid()));
        var layout = await context.Service.GetSpaceLayoutAsync(home_id);
        Assert.Equal(2, layout.Value!.Count);
    }

    [Fact]
    public async Task SpaceActionsById_EditAddAndDeleteUseTheGivenSpace()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync();
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var furniture_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var view_model = context.ViewModel;
        await view_model.InitializeAsync();
        await view_model.SelectSpaceByIdAsync(home_id);

        await view_model.EditSpaceByIdAsync(furniture_id);
        Assert.Equal(furniture_id, context.Dialogs.LastSpaceContext?.ExistingSpace?.Id);

        await view_model.AddSubspaceToSpaceAsync(furniture_id);
        Assert.Equal(furniture_id, context.Dialogs.LastSpaceContext?.ParentId);

        context.Dialogs.Confirmations.Enqueue(true);
        await view_model.DeleteSpaceByIdAsync(furniture_id);
        var layout = await context.Service.GetSpaceLayoutAsync(home_id);
        Assert.DoesNotContain(layout.Value!, item => item.Id == furniture_id);
    }

    private static (Scene3DBox Room, Scene3DBox Furniture, Scene3DBox Shelf, Scene3DBox Sibling) CreateHierarchy()
    {
        var room = CreateBox("Cocina", null) with { IsRoom = true, IsOpenContainer = true };
        var furniture = CreateBox("Alacena", room.Id) with { IsOpenContainer = true };
        var shelf = CreateBox("Estante", furniture.Id);
        var sibling = CreateBox("Cajón", furniture.Id);
        return (room, furniture, shelf, sibling);
    }

    private static Dictionary<Guid, Scene3DBox> Index(params Scene3DBox[] boxes) =>
        boxes.ToDictionary(box => box.Id);

    private static Scene3DBox CreateBox(string name, Guid? parent_id) =>
        new(Guid.NewGuid(), name, 0, 50, 0, 100, 100, 100, 0, "#4466AA")
        {
            ParentId = parent_id
        };
}
