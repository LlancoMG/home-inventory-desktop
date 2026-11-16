using HomeInventory.Application.Categories;
using HomeInventory.Application.Items;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.Services;

public sealed record ItemEditorContext(
    IReadOnlyList<CategoryDto> Categories,
    IReadOnlyList<SpaceOption> Spaces,
    Guid? DefaultSpaceId,
    bool IsEdit,
    ItemDetailDto? ExistingItem,
    UnitOfMeasure DefaultUnit = UnitOfMeasure.Unit);

public sealed record ItemEditorResult(
    Guid CategoryId,
    string Name,
    string Description,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    Guid SpaceId,
    decimal Quantity,
    DateOnly? ExpiryDate,
    string? Brand,
    string? Barcode,
    IReadOnlyDictionary<string, string>? ExtraData = null);

public sealed record SpaceEditorContext(
    IReadOnlyList<SpaceType> AllowedTypes,
    SpaceType SuggestedType,
    Guid? ParentId,
    string ParentName,
    int SiblingCount,
    bool IsEdit = false,
    SpaceDto? ExistingSpace = null,
    IReadOnlyList<SpaceOption>? MoveTargets = null,
    decimal? SuggestedPositionX = null,
    decimal? SuggestedPositionZ = null,
    SpaceShapeKind SuggestedShapeKind = SpaceShapeKind.Rectangle);

public sealed record SpaceEditorResult(
    SpaceType Type,
    string Name,
    string Description,
    string Color,
    decimal Width,
    decimal Height,
    decimal Depth,
    decimal PositionX,
    decimal PositionZ,
    Guid? ParentId = null,
    SpaceShapeKind ShapeKind = SpaceShapeKind.Rectangle,
    string ShapePoints = "");

public interface IDialogService
{
    bool Confirm(string title, string message);

    void ShowError(string message);

    void ShowInfo(string message);

    string? PickImageFile();

    ItemEditorResult? ShowItemEditor(ItemEditorContext context);

    SpaceEditorResult? ShowSpaceEditor(SpaceEditorContext context);

    bool ShowChangePassword();

    bool ShowPreferences();
}
