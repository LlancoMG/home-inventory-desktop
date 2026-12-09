using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

public sealed record AssistantDestination(
    Guid SpaceId,
    string Name,
    string Path);

public sealed record AssistantItemLot(
    Guid LotId,
    Guid SpaceId,
    string SpacePath,
    decimal Quantity,
    DateOnly? ExpiryDate);

public sealed record AssistantItemMatch(
    Guid ItemId,
    string Name,
    string CategoryName,
    string LocationPath,
    decimal TotalQuantity,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    IReadOnlyList<AssistantItemLot> Lots)
{
    public bool IsLowStock => TotalQuantity < MinimumStock;

    public string? Barcode { get; init; }
}

public sealed record AssistantCategoryField(
    string Key,
    string Label,
    CategoryFieldDataType DataType,
    IReadOnlyList<string> Options);

public sealed record AssistantCategoryOption(Guid CategoryId, string Name)
{
    public IReadOnlyList<AssistantCategoryField> Fields { get; init; } = [];
}

public sealed record AssistantNewItem(
    string Name,
    Guid CategoryId,
    string Description,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    Guid DestinationSpaceId,
    decimal Quantity,
    DateOnly? ExpiryDate = null,
    string? Brand = null,
    string? Barcode = null,
    IReadOnlyDictionary<string, string>? ExtraData = null);

public sealed record AssistantStockAddition(
    Guid ItemId,
    Guid SpaceId,
    decimal Quantity,
    DateOnly? ExpiryDate = null);

public sealed record AssistantFoodItem(
    string Name,
    decimal Quantity,
    UnitOfMeasure Unit,
    DateOnly? ExpiryDate);

/// <summary>Lote con vencimiento para la consulta «¿qué está por vencer?».</summary>
public sealed record AssistantExpiringLot(
    string ItemName,
    decimal Quantity,
    UnitOfMeasure Unit,
    DateOnly ExpiryDate,
    string LocationPath);

/// <summary>
/// Lotes vencidos o que vencen hasta <see cref="Today"/> más <see cref="Days"/>,
/// ordenados por fecha. <see cref="Days"/> es el pedido o, si no se indicó, el
/// aviso de vencimiento configurado en el hogar.
/// </summary>
public sealed record AssistantExpiryReport(
    DateOnly Today,
    int Days,
    IReadOnlyList<AssistantExpiringLot> Lots);

public sealed record AssistantItemUpdate(
    Guid ItemId,
    string? Description = null,
    string? Brand = null,
    decimal? MinimumStock = null,
    IReadOnlyDictionary<string, string>? ExtraData = null);
