using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Items;

public sealed record ItemDto(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string Name,
    string Description,
    string? Barcode,
    string? Brand,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    int? ExpiryAlertDaysOverride,
    decimal? PurchasePrice,
    DateOnly? PurchaseDate,
    DateOnly? WarrantyUntil,
    string? SerialNumber,
    IReadOnlyList<string> Tags,
    string Notes,
    IReadOnlyDictionary<string, string> ExtraData,
    long Version);

public sealed record ItemStockLotDto(
    Guid Id,
    Guid SpaceId,
    string SpaceName,
    decimal Quantity,
    DateOnly? ExpiryDate,
    string Status);

public sealed record ItemDetailDto(
    ItemDto Item,
    IReadOnlyList<ItemStockLotDto> StockLots,
    Guid? PrimaryAttachmentId = null);
