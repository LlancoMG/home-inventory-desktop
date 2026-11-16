using HomeInventory.Application.Common;

namespace HomeInventory.Application.Barcodes;

/// <summary>
/// Valida el código y delega la consulta en <see cref="IBarcodeLookup"/>. La
/// caché y el acceso a Open Food Facts quedan detrás del puerto.
/// </summary>
public sealed class LookupBarcodeHandler
{
    private readonly IBarcodeLookup _lookup;

    public LookupBarcodeHandler(IBarcodeLookup lookup)
    {
        _lookup = lookup;
    }

    public Task<Result<BarcodeProductDto>> HandleAsync(
        string barcode,
        CancellationToken cancellation_token = default)
    {
        var normalized = (barcode ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return Task.FromResult(Result<BarcodeProductDto>.Failure(BarcodeErrors.Empty));
        }

        if (normalized.Length is < 6 or > 14 || !normalized.All(char.IsAsciiDigit))
        {
            return Task.FromResult(Result<BarcodeProductDto>.Failure(BarcodeErrors.InvalidFormat));
        }

        return _lookup.LookupAsync(normalized, cancellation_token);
    }
}
