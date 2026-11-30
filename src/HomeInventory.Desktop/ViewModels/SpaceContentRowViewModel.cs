using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Items;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>
/// Fila plana de la tabla de contenido. Puede representar un subespacio o un
/// artículo con stock; la jerarquía interna no se muestra, solo el nombre del
/// contenedor y su ruta. Los elementos con varios lotes se agrupan en una sola
/// fila con la cantidad total.
/// </summary>
public sealed class SpaceContentRowViewModel
{
    private SpaceContentRowViewModel(
        Guid? space_id,
        Guid? item_id,
        string name,
        string type_label,
        string quantity_label,
        string location_label,
        string status_label,
        string space_name)
    {
        SpaceId = space_id;
        ItemId = item_id;
        Name = name;
        TypeLabel = type_label;
        QuantityLabel = quantity_label;
        LocationLabel = location_label;
        StatusLabel = status_label;
        SpaceName = space_name;
    }

    public Guid? SpaceId { get; }

    public Guid? ItemId { get; }

    public string Name { get; }

    public string TypeLabel { get; }

    public string QuantityLabel { get; }

    public string LocationLabel { get; }

    public string StatusLabel { get; }

    /// <summary>Nombre del espacio cuyos elementos se están listando.</summary>
    public string SpaceName { get; }

    public bool IsItem => ItemId is not null;

    public string AccessibleName =>
        $"{Name}, {TypeLabel}, {QuantityLabel}, {LocationLabel}, {StatusLabel}";

    public static SpaceContentRowViewModel ForSpace(
        SpaceDto space,
        string space_name,
        string location_label) =>
        new(
            space.Id,
            null,
            space.Name,
            DisplayText.ForSpaceType(space.Type),
            "—",
            location_label,
            "—",
            space_name);

    public static SpaceContentRowViewModel ForItem(
        Guid item_id,
        string item_name,
        IReadOnlyList<SpaceStockLotDto> lots,
        string space_name,
        string location_label,
        DateOnly today)
    {
        var total_quantity = lots.Sum(lot => lot.Quantity);
        var unit = lots
            .Select(lot => lot.Unit)
            .FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate)) ?? string.Empty;
        var unit_label = Enum.TryParse<UnitOfMeasure>(unit, out var parsed_unit)
            ? DisplayText.ForUnit(parsed_unit)
            : unit;
        var quantity_label = unit_label.Length == 0
            ? DisplayText.ForQuantity(total_quantity)
            : $"{DisplayText.ForQuantity(total_quantity)} {unit_label}";

        var status_label = lots.Any(lot => lot.ExpiryDate is { } expiry && expiry < today)
            ? "Vencido"
            : lots.Any(lot => DisplayText.IsExpiringSoon(lot.ExpiryDate, today))
                ? "Por vencer"
                : "Disponible";

        return new SpaceContentRowViewModel(
            null,
            item_id,
            item_name,
            "Artículo",
            quantity_label,
            location_label,
            status_label,
            space_name);
    }
}
