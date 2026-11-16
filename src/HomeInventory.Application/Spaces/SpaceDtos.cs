using HomeInventory.Domain.Spaces;

namespace HomeInventory.Application.Spaces;

public sealed record SpaceDto(
    Guid Id,
    Guid? ParentId,
    SpaceType Type,
    string Name,
    string Description,
    decimal PositionX,
    decimal PositionY,
    decimal PositionZ,
    decimal Width,
    decimal Height,
    decimal Depth,
    decimal RotationYDegrees,
    string Color,
    int SortOrder,
    long Version,
    SpaceShapeKind ShapeKind = SpaceShapeKind.Rectangle,
    string ShapePoints = "");

public sealed record SpaceTreeItemDto(
    Guid Id,
    Guid? ParentId,
    SpaceType Type,
    string Name,
    string Color,
    int SortOrder,
    IReadOnlyList<SpaceTreeItemDto> Children);

public sealed record SpaceStockLotDto(
    Guid LotId,
    Guid ItemId,
    string ItemName,
    decimal Quantity,
    string Unit,
    DateOnly? ExpiryDate,
    string Status);

public sealed record SpaceContentsDto(
    SpaceDto Space,
    IReadOnlyList<SpaceDto> ChildSpaces,
    IReadOnlyList<SpaceStockLotDto> StockLots);

public sealed record SpaceLayoutItemDto(
    Guid Id,
    Guid? ParentId,
    SpaceType Type,
    string Name,
    string Color,
    decimal AbsoluteX,
    decimal AbsoluteY,
    decimal AbsoluteZ,
    decimal Width,
    decimal Height,
    decimal Depth,
    decimal RotationYDegrees,
    SpaceShapeKind ShapeKind = SpaceShapeKind.Rectangle,
    string ShapePoints = "");
