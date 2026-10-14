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

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
