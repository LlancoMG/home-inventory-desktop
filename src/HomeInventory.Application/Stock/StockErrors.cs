using HomeInventory.Application.Common;

namespace HomeInventory.Application.Stock;

public static class StockErrors
{
    public static readonly Error LotNotFound = new("Stock.LotNotFound", "No se encontró el lote.", ErrorType.NotFound);
    public static readonly Error ItemNotFound = new("Stock.ItemNotFound", "No se encontró el artículo.", ErrorType.NotFound);
    public static readonly Error SpaceNotFound = new("Stock.SpaceNotFound", "No se encontró el espacio.", ErrorType.NotFound);
    public static readonly Error InsufficientQuantity = new("Stock.InsufficientQuantity", "La cantidad resultante no puede ser negativa.", ErrorType.Validation);
    public static readonly Error InvalidDestination = new("Stock.InvalidDestination", "El espacio destino debe ser válido y distinto al origen.", ErrorType.Validation);
    public static readonly Error InvalidTransfer = new("Stock.InvalidTransfer", "La cantidad trasladada debe ser mayor que cero y no superar el lote.", ErrorType.Validation);
}
