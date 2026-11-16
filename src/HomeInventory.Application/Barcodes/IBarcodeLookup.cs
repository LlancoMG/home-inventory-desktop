using HomeInventory.Application.Common;

namespace HomeInventory.Application.Barcodes;

/// <summary>
/// Puerto de consulta de códigos de barras en un servicio externo. La
/// implementación concreta vive en Infrastructure para que Application no
/// dependa de HTTP ni de Open Food Facts.
/// </summary>
public interface IBarcodeLookup
{
    Task<Result<BarcodeProductDto>> LookupAsync(
        string barcode,
        CancellationToken cancellation_token = default);
}
