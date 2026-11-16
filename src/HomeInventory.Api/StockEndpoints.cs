using HomeInventory.Application.Stock;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class StockEndpoints
{
    public static RouteGroupBuilder MapStockEndpoints(this RouteGroupBuilder api)
    {
        var lots = api.MapGroup("/stock-lots")
            .RequireAuthorization()
            .AddEndpointFilter<HouseholdAccessFilter>();

        lots.MapPost("/{id:guid}/transfer", TransferAsync)
            .WithName("TransferStockLot")
            .WithTags("Stock")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        lots.MapPost("/{id:guid}/adjust", AdjustAsync)
            .WithName("AdjustStockLot")
            .WithTags("Stock")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        lots.MapPost("/{id:guid}/remove", RemoveAsync)
            .WithName("RemoveStockLot")
            .WithTags("Stock")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return lots;
    }

    private static async Task<IResult> TransferAsync(
        Guid id,
        TransferLotRequest? request,
        TransferLotHandler handler,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var result = await handler.HandleAsync(
            new TransferLotCommand(id, request.DestinationSpaceId, request.Quantity),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> AdjustAsync(
        Guid id,
        AdjustStockRequest? request,
        AdjustStockHandler handler,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var result = await handler.HandleAsync(
            new AdjustStockCommand(id, request.NewQuantity, request.Reason),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> RemoveAsync(
        Guid id,
        RemoveStockRequest? request,
        RemoveStockHandler handler,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var result = await handler.HandleAsync(
            new RemoveStockCommand(id, request.Quantity, request.Reason),
            cancellation_token);
        return ApiResults.FromResult(result);
    }
}
