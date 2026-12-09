using HomeInventory.Domain.Common;
using HomeInventory.Domain.Stock;

namespace HomeInventory.Domain.Items;

public sealed record ItemCreation(Item Item, StockLot FirstLot);

public sealed class Item : Entity
{
    private Item() : base()
    {
        Name = string.Empty;
        Description = string.Empty;
        ExtraData = new Dictionary<string, string>();
    }

    private Item(
        Guid household_id,
        Guid category_id,
        string name,
        string description,
        UnitOfMeasure unit,
        decimal minimum_stock,
        string? barcode,
        string? brand,
        IReadOnlyDictionary<string, string> extra_data) : base(household_id)
    {
        CategoryId = category_id;
        Name = name;
        Description = description;
        Unit = unit;
        MinimumStock = minimum_stock;
        Barcode = barcode;
        Brand = brand;
        ExtraData = extra_data;
    }

    public Guid CategoryId { get; private set; }

    public string Name { get; private set; }

    public string Description { get; private set; }

    public string? Barcode { get; private set; }

    public string? Brand { get; private set; }

    public UnitOfMeasure Unit { get; private set; }

    public decimal MinimumStock { get; private set; }

    public int? ExpiryAlertDaysOverride { get; private set; }

    public decimal? PurchasePrice { get; private set; }

    public DateOnly? PurchaseDate { get; private set; }

    public DateOnly? WarrantyUntil { get; private set; }

    public string? SerialNumber { get; private set; }

    public IReadOnlyList<string> Tags { get; private set; } = [];

    public string Notes { get; private set; } = string.Empty;

    public IReadOnlyDictionary<string, string> ExtraData { get; private set; }

    public Guid? PrimaryAttachmentId { get; private set; }

    public static DomainResult<ItemCreation> Create(
        Guid household_id,
        Guid category_id,
        string name,
        string description,
        UnitOfMeasure unit,
        decimal minimum_stock,
        Guid first_space_id,
        decimal first_quantity,
        DateOnly? expiry_date,
        string? barcode,
        string? brand,
        IReadOnlyDictionary<string, string>? extra_data)
    {
        if (household_id == Guid.Empty || category_id == Guid.Empty || first_space_id == Guid.Empty)
        {
            return DomainResult<ItemCreation>.Failure("Item.InvalidOwner", "El hogar, la categoría y el espacio son obligatorios.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return DomainResult<ItemCreation>.Failure("Item.NameRequired", "El nombre del artículo es obligatorio.");
        }

        if (minimum_stock < 0 || first_quantity < 0)
        {
            return DomainResult<ItemCreation>.Failure("Item.InvalidStock", "El stock mínimo y la cantidad inicial no pueden ser negativos.");
        }

        var item = new Item(household_id, category_id, name.Trim(), description.Trim(), unit, minimum_stock, Normalize(barcode), Normalize(brand), extra_data ?? new Dictionary<string, string>());
        var lot_result = StockLot.Create(household_id, item.Id, first_space_id, first_quantity, expiry_date);
        if (!lot_result.IsSuccess)
        {
            return DomainResult<ItemCreation>.Failure(lot_result.Error!.Code, lot_result.Error.Message);
        }

        return DomainResult<ItemCreation>.Success(new ItemCreation(item, lot_result.Value!));
    }

    public DomainResult<Item> Update(
        string name,
        string description,
        UnitOfMeasure unit,
        decimal minimum_stock,
        string? barcode,
        string? brand,
        int? expiry_alert_days_override,
        decimal? purchase_price,
        DateOnly? purchase_date,
        DateOnly? warranty_until,
        string? serial_number,
        IReadOnlyList<string> tags,
        string notes,
        IReadOnlyDictionary<string, string> extra_data,
        DateTimeOffset occurred_at_utc)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return DomainResult<Item>.Failure("Item.NameRequired", "El nombre del artículo es obligatorio.");
        }

        Name = name.Trim();
        Description = description.Trim();
        Unit = unit;
        MinimumStock = minimum_stock;
        Barcode = Normalize(barcode);
        Brand = Normalize(brand);
        ExpiryAlertDaysOverride = expiry_alert_days_override;
        PurchasePrice = purchase_price;
        PurchaseDate = purchase_date;
        WarrantyUntil = warranty_until;
        SerialNumber = Normalize(serial_number);
        Tags = tags;
        Notes = notes;
        ExtraData = extra_data;
        MarkUpdated(occurred_at_utc);
        return DomainResult<Item>.Success(this);
    }

    public DomainResult<Item> ChangeCategory(
        Guid category_id,
        DateTimeOffset occurred_at_utc)
    {
        if (category_id == Guid.Empty)
        {
            return DomainResult<Item>.Failure(
                "Item.CategoryRequired",
                "La categoría es obligatoria.");
        }

        CategoryId = category_id;
        MarkUpdated(occurred_at_utc);
        return DomainResult<Item>.Success(this);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
