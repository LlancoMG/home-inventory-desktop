using HomeInventory.Application.Common;

namespace HomeInventory.Application.Items;

public static class ItemErrors
{
    public static readonly Error NotFound = new("Item.NotFound", "No se encontró el artículo.", ErrorType.NotFound);
    public static readonly Error CategoryNotFound = new("Item.CategoryNotFound", "No se encontró la categoría.", ErrorType.NotFound);
    public static readonly Error FirstSpaceNotFound = new("Item.FirstSpaceNotFound", "No se encontró el espacio inicial.", ErrorType.NotFound);
    public static readonly Error HasContent = new("Item.HasContent", "El artículo tiene lotes activos y no puede eliminarse.", ErrorType.Validation);
}
