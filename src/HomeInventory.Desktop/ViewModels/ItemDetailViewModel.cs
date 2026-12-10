using HomeInventory.Application.Items;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Items;

namespace HomeInventory.Desktop.ViewModels;

public sealed class ItemLotRowViewModel : ILotRowViewModel
{
    public ItemLotRowViewModel(ItemStockLotDto lot, DateOnly today)
    {
        Id = lot.Id;
        SpaceId = lot.SpaceId;
        SpaceName = lot.SpaceName;
        Quantity = lot.Quantity;
        ExpiryDate = lot.ExpiryDate;
        Status = lot.Status;
        ExpiryLabel = DisplayText.ForExpiry(lot.ExpiryDate, today);
        IsExpiringSoon = DisplayText.IsExpiringSoon(lot.ExpiryDate, today);
    }

    public Guid Id { get; }

    public Guid SpaceId { get; }

    public string SpaceName { get; }

    public decimal Quantity { get; }

    public DateOnly? ExpiryDate { get; }

    public string Status { get; }

    public string ExpiryLabel { get; }

    public bool IsExpiringSoon { get; }

    public string QuantityLabel => DisplayText.ForQuantity(Quantity);

    public string StatusLabel => Status == "Active" ? "Activo" : "Agotado";

    Guid ILotRowViewModel.LotId => Id;

    public string Description => $"el lote en «{SpaceName}» ({ExpiryLabel.ToLowerInvariant()})";
}

public sealed class SpaceLotRowViewModel : ILotRowViewModel
{
    public SpaceLotRowViewModel(SpaceStockLotDto lot, DateOnly today)
    {
        LotId = lot.LotId;
        ItemId = lot.ItemId;
        ItemName = lot.ItemName;
        Quantity = lot.Quantity;
        Unit = lot.Unit;
        ExpiryDate = lot.ExpiryDate;
        Status = lot.Status;
        ExpiryLabel = DisplayText.ForExpiry(lot.ExpiryDate, today);
        IsExpiringSoon = DisplayText.IsExpiringSoon(lot.ExpiryDate, today);
    }

    public Guid LotId { get; }

    public Guid ItemId { get; }

    public string ItemName { get; }

    public decimal Quantity { get; }

    public string Unit { get; }

    public DateOnly? ExpiryDate { get; }

    public string Status { get; }

    public string ExpiryLabel { get; }

    public bool IsExpiringSoon { get; }

    public string QuantityLabel => DisplayText.ForQuantity(Quantity);

    public string Description => $"el lote de «{ItemName}» ({ExpiryLabel.ToLowerInvariant()})";

    public string UnitLabel =>
        Enum.TryParse<UnitOfMeasure>(Unit, out var unit) ? DisplayText.ForUnit(unit) : Unit;
}

public sealed class ItemDetailViewModel
{
    public ItemDetailViewModel(ItemDetailDto detail, string location_path, DateOnly today)
    {
        Detail = detail;
        LocationPath = string.IsNullOrWhiteSpace(location_path) ? "Sin ubicación" : location_path;
        Lots = detail.StockLots
            .Where(lot => lot.Status == "Active")
            .Select(lot => new ItemLotRowViewModel(lot, today))
            .ToList();
    }

    public ItemDetailDto Detail { get; }

    public string LocationPath { get; }

    public IReadOnlyList<ItemLotRowViewModel> Lots { get; }

    public string Name => Detail.Item.Name;

    public string CategoryName => Detail.Item.CategoryName;

    public string Description =>
        string.IsNullOrWhiteSpace(Detail.Item.Description) ? "Sin descripción" : Detail.Item.Description;

    public string UnitLabel => DisplayText.ForUnit(Detail.Item.Unit);

    public decimal TotalQuantity => Lots.Sum(lot => lot.Quantity);

    public string TotalLabel => $"{DisplayText.ForQuantity(TotalQuantity)} {UnitLabel}";

    public string MinimumStockLabel => $"{DisplayText.ForQuantity(Detail.Item.MinimumStock)} {UnitLabel}";

    public bool IsLowStock => TotalQuantity > 0 && TotalQuantity <= Detail.Item.MinimumStock;

    public string StatusLabel =>
        TotalQuantity == 0
            ? "Sin stock"
            : IsLowStock
                ? "Stock bajo"
                : "Disponible";

    public string BrandLabel =>
        string.IsNullOrWhiteSpace(Detail.Item.Brand) ? "Sin marca" : Detail.Item.Brand!;

    public string BarcodeLabel =>
        string.IsNullOrWhiteSpace(Detail.Item.Barcode) ? "Sin código de barras" : Detail.Item.Barcode!;

    public string TagsLabel =>
        Detail.Item.Tags.Count == 0 ? "Sin etiquetas" : string.Join(", ", Detail.Item.Tags);

    public string NotesLabel =>
        string.IsNullOrWhiteSpace(Detail.Item.Notes) ? "Sin notas" : Detail.Item.Notes;

    public bool HasBrand => !string.IsNullOrWhiteSpace(Detail.Item.Brand);

    public bool HasBarcode => !string.IsNullOrWhiteSpace(Detail.Item.Barcode);

    public bool HasTags => Detail.Item.Tags.Count > 0;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Detail.Item.Notes);

    public string PhotoHint => "Sin foto";
}

public sealed record StatusFilterOption(string Label, ItemStatusFilter? Filter);
