using HomeInventory.Application.Barcodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class LookupEndpoints
{
    public static RouteGroupBuilder MapLookupEndpoints(this RouteGroupBuilder api)
    {
        var lookup = api.MapGroup("/lookup")
            .RequireAuthorization()
            .WithTags("Códigos de barras");

        lookup.MapGet("/barcode/{code}", LookupAsync)
            .WithName("LookupBarcode")
            .Produces<BarcodeProductDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return api;
    }

    private static async Task<IResult> LookupAsync(
        string code,
        LookupBarcodeHandler handler,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(code, cancellation_token);
        return ApiResults.FromResult(result);
    }
}
