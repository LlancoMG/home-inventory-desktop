using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Stock;

public enum StockLotStatus
{
    Active,
    Depleted
}

public sealed record StockTransfer(StockLot SourceLot, StockLot DestinationLot);

public sealed class StockLot : Entity
{
    private StockLot() : base()
    {
    }

    private StockLot(Guid household_id, Guid item_id, Guid space_id, decimal quantity, DateOnly? expiry_date, DateTimeOffset received_at_utc, string? notes) : base(household_id)
    {
        ItemId = item_id;
        SpaceId = space_id;
        Quantity = quantity;
        ExpiryDate = expiry_date;
        ReceivedAt = received_at_utc;
        Notes = notes;
        Status = quantity == 0 ? StockLotStatus.Depleted : StockLotStatus.Active;
    }

    public Guid ItemId { get; private set; }

    public Guid SpaceId { get; private set; }

    public decimal Quantity { get; private set; }

    public DateOnly? ExpiryDate { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public string? Notes { get; private set; }

    public StockLotStatus Status { get; private set; }

    public static DomainResult<StockLot> Create(Guid household_id, Guid item_id, Guid space_id, decimal quantity, DateOnly? expiry_date, DateTimeOffset? received_at_utc = null, string? notes = null)
    {
        if (household_id == Guid.Empty || item_id == Guid.Empty || space_id == Guid.Empty)
        {
            return DomainResult<StockLot>.Failure("Stock.InvalidOwner", "El hogar, el artículo y el espacio son obligatorios.");
        }

        if (quantity < 0)
        {
            return DomainResult<StockLot>.Failure("Stock.QuantityNegative", "La cantidad no puede ser negativa.");
        }

        return DomainResult<StockLot>.Success(new StockLot(household_id, item_id, space_id, quantity, expiry_date, received_at_utc ?? DateTimeOffset.UtcNow, Normalize(notes)));
    }

    public DomainResult<StockLot> Adjust(decimal quantity, DateTimeOffset occurred_at_utc)
    {
        if (Quantity + quantity < 0)
        {
            return DomainResult<StockLot>.Failure("Stock.InsufficientQuantity", "La cantidad resultante no puede ser negativa.");
        }

        Quantity += quantity;
        Status = Quantity == 0 ? StockLotStatus.Depleted : StockLotStatus.Active;
        MarkUpdated(occurred_at_utc);
        return DomainResult<StockLot>.Success(this);
    }

    public DomainResult<StockTransfer> TransferPartiallyTo(Guid destination_space_id, decimal quantity, DateTimeOffset occurred_at_utc)
    {
        if (destination_space_id == Guid.Empty || destination_space_id == SpaceId)
        {
            return DomainResult<StockTransfer>.Failure("Stock.InvalidDestination", "El espacio destino debe ser válido y distinto al origen.");
        }

        if (quantity <= 0 || quantity > Quantity)
        {
            return DomainResult<StockTransfer>.Failure("Stock.InvalidTransfer", "La cantidad trasladada debe ser mayor que cero y no superar el lote.");
        }

        var destination_result = Create(HouseholdId, ItemId, destination_space_id, quantity, ExpiryDate);
        if (!destination_result.IsSuccess)
        {
            return DomainResult<StockTransfer>.Failure(destination_result.Error!.Code, destination_result.Error.Message);
        }

        var source_result = Adjust(-quantity, occurred_at_utc);
        if (!source_result.IsSuccess)
        {
            return DomainResult<StockTransfer>.Failure(source_result.Error!.Code, source_result.Error.Message);
        }

        return DomainResult<StockTransfer>.Success(new StockTransfer(this, destination_result.Value!));
    }

    public DomainResult<StockLot> ChangeExpiry(
        DateOnly? expiry_date,
        DateTimeOffset occurred_at_utc)
    {
        ExpiryDate = expiry_date;
        MarkUpdated(occurred_at_utc);
        return DomainResult<StockLot>.Success(this);
    }

    public bool CanMergeWith(StockLot other_lot) =>
        other_lot.Id != Id &&
        other_lot.HouseholdId == HouseholdId &&
        other_lot.ItemId == ItemId &&
        other_lot.SpaceId == SpaceId &&
        other_lot.ExpiryDate == ExpiryDate;

    public DomainResult<StockLot> MergeFrom(StockLot other_lot, DateTimeOffset occurred_at_utc)
    {
        if (!CanMergeWith(other_lot))
        {
            return DomainResult<StockLot>.Failure("Stock.CannotMergeLots", "Solo se pueden fusionar lotes del mismo artículo, espacio y vencimiento.");
        }

        var add_result = Adjust(other_lot.Quantity, occurred_at_utc);
        if (!add_result.IsSuccess)
        {
            return add_result;
        }

        other_lot.Adjust(-other_lot.Quantity, occurred_at_utc);
        return add_result;
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
