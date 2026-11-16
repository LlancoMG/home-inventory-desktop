using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeInventory.Application.Barcodes;
using HomeInventory.Application.Common;

namespace HomeInventory.Infrastructure.Barcodes;

/// <summary>
/// Consulta Open Food Facts por código de barras. El servicio externo devuelve
/// <c>status = 1</c> con el producto o <c>status = 0</c> cuando no lo conoce.
/// </summary>
public sealed class OpenFoodFactsBarcodeLookup : IBarcodeLookup
{
    public const string source = "Open Food Facts";
    public const string base_address = "https://world.openfoodfacts.org/";
    public const string user_agent = "HomeInventory/1.0 (inventario del hogar)";

    private const string product_fields =
        "code,product_name,brands,quantity,image_front_small_url,image_url";

    private static readonly JsonSerializerOptions json_options =
        new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http_client;

    public OpenFoodFactsBarcodeLookup(HttpClient http_client)
    {
        _http_client = http_client;
    }

    public async Task<Result<BarcodeProductDto>> LookupAsync(
        string barcode,
        CancellationToken cancellation_token = default)
    {
        try
        {
            var path =
                $"api/v2/product/{Uri.EscapeDataString(barcode)}.json?fields={product_fields}";
            using var response = await _http_client.GetAsync(path, cancellation_token);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return Result<BarcodeProductDto>.Failure(BarcodeErrors.NotFound);
            }

            if (!response.IsSuccessStatusCode)
            {
                return Result<BarcodeProductDto>.Failure(BarcodeErrors.Unavailable);
            }

            await using var stream =
                await response.Content.ReadAsStreamAsync(cancellation_token);
            var payload = await JsonSerializer.DeserializeAsync<OpenFoodFactsResponse>(
                stream,
                json_options,
                cancellation_token);

            var product = payload?.Product;
            if (payload?.Status != 1 || product is null ||
                string.IsNullOrWhiteSpace(product.ProductName))
            {
                return Result<BarcodeProductDto>.Failure(BarcodeErrors.NotFound);
            }

            return Result<BarcodeProductDto>.Success(new BarcodeProductDto(
                barcode,
                product.ProductName.Trim(),
                FirstBrand(product.Brands),
                Normalize(product.Quantity),
                NormalizeImage(product.ImageFrontSmallUrl) ?? NormalizeImage(product.ImageUrl),
                source));
        }
        catch (OperationCanceledException) when (cancellation_token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return Result<BarcodeProductDto>.Failure(BarcodeErrors.Unavailable);
        }
    }

    private static string? FirstBrand(string? brands)
    {
        var value = Normalize(brands);
        if (value is null)
        {
            return null;
        }

        var first = value.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(brand => brand.Trim())
            .FirstOrDefault(brand => brand.Length > 0);
        return first;
    }

    private static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static string? NormalizeImage(string? value)
    {
        var trimmed = Normalize(value);
        if (trimmed is null || !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return null;
        }

        return uri.Scheme is "http" or "https" ? uri.ToString() : null;
    }

    private sealed record OpenFoodFactsResponse(
        [property: JsonPropertyName("status")] int Status,
        [property: JsonPropertyName("product")] OpenFoodFactsProduct? Product);

    private sealed record OpenFoodFactsProduct(
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("product_name")] string? ProductName,
        [property: JsonPropertyName("brands")] string? Brands,
        [property: JsonPropertyName("quantity")] string? Quantity,
        [property: JsonPropertyName("image_front_small_url")] string? ImageFrontSmallUrl,
        [property: JsonPropertyName("image_url")] string? ImageUrl);
}
