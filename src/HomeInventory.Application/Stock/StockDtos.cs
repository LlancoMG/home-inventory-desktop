using HomeInventory.Domain.Stock;

namespace HomeInventory.Application.Stock;

public sealed record StockMovementDto(
    Guid Id,
    Guid ItemId,
    Guid LotId,
    StockMovementType Type,
    decimal Quantity,
    Guid? FromSpaceId,
    Guid? ToSpaceId,
    string? Reason,
    DateTimeOffset OccurredAtUtc,
    Guid UserId);

public sealed record MovementHistoryDto(
    Guid ItemId,
    string ItemName,
    IReadOnlyList<StockMovementDto> Movements);
