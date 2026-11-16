using HomeInventory.Application.Barcodes;
using HomeInventory.Application.Common;

namespace HomeInventory.Api.Tests;

/// <summary>
/// Doble en memoria de <see cref="IBarcodeLookup"/> para las pruebas de la API.
/// Registra las llamadas y permite fijar el resultado por código.
/// </summary>
internal sealed class FakeBarcodeLookup : IBarcodeLookup
{
    public const string known_barcode = "3017620422003";

    private readonly Dictionary<string, Result<BarcodeProductDto>> _results =
        new(StringComparer.Ordinal);

    public List<string> Calls { get; } = new();

    public FakeBarcodeLookup WithProduct(
        string barcode,
        string name,
        string? brand = null,
        string? quantity = null,
        string? image_url = null)
    {
        _results[barcode] = Result<BarcodeProductDto>.Success(
            new BarcodeProductDto(
                barcode,
                name,
                brand,
                quantity,
                image_url,
                "Open Food Facts"));
        return this;
    }

    public FakeBarcodeLookup WithError(string barcode, Error error)
    {
        _results[barcode] = Result<BarcodeProductDto>.Failure(error);
        return this;
    }

    public FakeBarcodeLookup WithDefaults()
    {
        WithProduct(
            known_barcode,
            "Nutella",
            "Ferrero",
            "400 g",
            "https://images.openfoodfacts.org/nutella.jpg");
        WithError("0000000000000", BarcodeErrors.NotFound);
        WithError("1111111111111", BarcodeErrors.Unavailable);
        return this;
    }

    public Task<Result<BarcodeProductDto>> LookupAsync(
        string barcode,
        CancellationToken cancellation_token = default)
    {
        Calls.Add(barcode);
        return Task.FromResult(
            _results.TryGetValue(barcode, out var result)
                ? result
                : Result<BarcodeProductDto>.Failure(BarcodeErrors.NotFound));
    }
}
