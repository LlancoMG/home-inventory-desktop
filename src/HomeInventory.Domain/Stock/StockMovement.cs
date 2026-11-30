using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Stock;

public enum StockMovementType
{
    In,
    Out,
    Transfer,
    Adjustment,
    Loan,
    LoanReturn
}

public sealed class StockMovement : Entity
{
    private StockMovement() : base()
    {
    }

    private StockMovement(
        Guid household_id,
        Guid item_id,
        Guid lot_id,
        StockMovementType type,
        decimal quantity,
        Guid? from_space_id,
        Guid? to_space_id,
        string? reason,
        DateTimeOffset occurred_at_utc,
        Guid user_id,
        string? device_id) : base(household_id)
    {
        ItemId = item_id;
        LotId = lot_id;
        Type = type;
        Quantity = quantity;
        FromSpaceId = from_space_id;
        ToSpaceId = to_space_id;
        Reason = reason;
        OccurredAtUtc = occurred_at_utc;
        UserId = user_id;
        DeviceId = device_id;
    }

    public Guid ItemId { get; private set; }

    public Guid LotId { get; private set; }

    public StockMovementType Type { get; private set; }

    public decimal Quantity { get; private set; }

    public Guid? FromSpaceId { get; private set; }

    public Guid? ToSpaceId { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public Guid UserId { get; private set; }

    public string? DeviceId { get; private set; }

    public static DomainResult<StockMovement> Create(
        Guid household_id,
        Guid item_id,
        Guid lot_id,
        StockMovementType type,
        decimal quantity,
        Guid? from_space_id,
        Guid? to_space_id,
        string? reason,
        DateTimeOffset occurred_at_utc,
        Guid user_id,
        string? device_id)
    {
        if (household_id == Guid.Empty || item_id == Guid.Empty || lot_id == Guid.Empty || user_id == Guid.Empty)
        {
            return DomainResult<StockMovement>.Failure("StockMovement.InvalidOwner", "El hogar, el artículo, el lote y el usuario son obligatorios.");
        }

        if (quantity <= 0)
        {
            return DomainResult<StockMovement>.Failure("StockMovement.InvalidQuantity", "La cantidad del movimiento debe ser mayor que cero.");
        }

        if (type == StockMovementType.Transfer &&
            (from_space_id is null || to_space_id is null || from_space_id == to_space_id))
        {
            return DomainResult<StockMovement>.Failure("StockMovement.InvalidTransfer", "Un traslado requiere espacios de origen y destino diferentes.");
        }

        if (type == StockMovementType.In && to_space_id is null)
        {
            return DomainResult<StockMovement>.Failure("StockMovement.DestinationRequired", "Una entrada requiere espacio destino.");
        }

        if (type == StockMovementType.Out && from_space_id is null)
        {
            return DomainResult<StockMovement>.Failure("StockMovement.SourceRequired", "Una salida requiere espacio origen.");
        }

        if (type == StockMovementType.Loan && from_space_id is null)
        {
            return DomainResult<StockMovement>.Failure("StockMovement.SourceRequired", "Un préstamo requiere espacio origen.");
        }

        if (type == StockMovementType.LoanReturn && to_space_id is null)
        {
            return DomainResult<StockMovement>.Failure("StockMovement.DestinationRequired", "Una devolución requiere espacio destino.");
        }

        return DomainResult<StockMovement>.Success(new StockMovement(
            household_id,
            item_id,
            lot_id,
            type,
            quantity,
            from_space_id,
            to_space_id,
            Normalize(reason),
            occurred_at_utc,
            user_id,
            Normalize(device_id)));
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
