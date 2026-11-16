namespace HomeInventory.Application.Barcodes;

/// <summary>
/// Datos de un producto obtenidos de una base externa de códigos de barras.
/// Solo se usan para completar el formulario; el artículo se guarda con los
/// datos que confirme el usuario.
/// </summary>
public sealed record BarcodeProductDto(
    string Barcode,
    string Name,
    string? Brand,
    string? Quantity,
    string? ImageUrl,
    string Source);
