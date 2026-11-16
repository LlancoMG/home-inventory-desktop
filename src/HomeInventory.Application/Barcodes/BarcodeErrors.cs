using HomeInventory.Application.Common;

namespace HomeInventory.Application.Barcodes;

public static class BarcodeErrors
{
    public static readonly Error Empty = new(
        "Barcode.Empty",
        "El código de barras no puede estar vacío.",
        ErrorType.Validation);

    public static readonly Error InvalidFormat = new(
        "Barcode.InvalidFormat",
        "El código debe tener entre 6 y 14 dígitos.",
        ErrorType.Validation);

    public static readonly Error NotFound = new(
        "Barcode.NotFound",
        "No encontramos datos para este código de barras.",
        ErrorType.NotFound);

    public static readonly Error Unavailable = new(
        "Barcode.Unavailable",
        "No se pudo consultar el servicio de códigos de barras. Inténtalo de nuevo.",
        ErrorType.Unavailable);
}
