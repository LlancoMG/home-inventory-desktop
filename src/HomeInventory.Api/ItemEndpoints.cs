using HomeInventory.Application.Items;
using HomeInventory.Application.Search;
using HomeInventory.Application.Stock;
using HomeInventory.Domain.Items;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class ItemEndpoints
{
    public static RouteGroupBuilder MapItemEndpoints(this RouteGroupBuilder api)
    {
        var items = api.MapGroup("/items")
            .RequireAuthorization()
            .AddEndpointFilter<HouseholdAccessFilter>();

        items.MapGet("", SearchAsync)
            .WithName("SearchItems")
            .WithTags("Artículos")
            .Produces<SearchResultsDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        items.MapGet("/{id:guid}", GetDetailAsync)
            .WithName("GetItemDetail")
            .WithTags("Artículos")
            .Produces<ItemDetailDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        items.MapPost("", CreateAsync)
            .WithName("CreateItem")
            .WithTags("Artículos")
            .Produces<CreatedResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        items.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateItem")
            .WithTags("Artículos")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        items.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteItem")
            .WithTags("Artículos")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        items.MapPost("/{id:guid}/move", MoveAsync)
            .WithName("MoveItem")
            .WithTags("Artículos")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        items.MapPost("/{id:guid}/stock", AddStockAsync)
            .WithName("AddItemStock")
            .WithTags("Stock")
            .Produces<CreatedResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        items.MapGet("/{id:guid}/movements", GetMovementsAsync)
            .WithName("GetItemMovements")
            .WithTags("Stock")
            .Produces<MovementHistoryDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        return items;
    }

    private static async Task<IResult> SearchAsync(
        string? search,
        Guid? categoryId,
        Guid? spaceId,
        string? status,
        int? limit,
        SearchItemsHandler handler,
        CancellationToken cancellation_token)
    {
        var effective_limit = limit ?? 50;
        if (effective_limit is < 1 or > 200)
        {
            return ApiProblemDetails.FromError(ApiErrors.InvalidLimit);
        }

        ItemStatusFilter? status_filter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ItemStatusFilter>(status, ignoreCase: true, out var parsed_status))
            {
                return ApiProblemDetails.FromError(ApiErrors.InvalidStatus);
            }

            status_filter = parsed_status;
        }

        var result = await handler.HandleAsync(
            new SearchItemsQuery(
                search ?? string.Empty,
                categoryId,
                spaceId,
                status_filter,
                effective_limit),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> GetDetailAsync(
        Guid id,
        GetItemDetailHandler handler,
        HttpContext http_context,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new GetItemDetailQuery(id),
            cancellation_token);

        if (result.IsSuccess)
        {
            http_context.Response.Headers.ETag =
                ApiConcurrency.ToETag(result.Value!.Item.Version);
        }

        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> CreateAsync(
        CreateItemRequest? request,
        CreateItemHandler handler,
        IItemSearchIndexer search_indexer,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var command = new CreateItemCommand(
            request.CategoryId,
            request.Name ?? string.Empty,
            request.Description ?? string.Empty,
            request.Unit,
            request.MinimumStock,
            request.FirstSpaceId,
            request.FirstQuantity,
            request.ExpiryDate,
            request.Barcode,
            request.Brand,
            request.ExtraData);

        var result = await handler.HandleAsync(command, cancellation_token);
        if (result.IsFailure)
        {
            return ApiProblemDetails.FromError(result.Error!);
        }

        await search_indexer.IndexItemAsync(result.Value, cancellation_token);
        return ApiResults.Created(
            $"{ApiEndpoints.version_prefix}/items/{result.Value}",
            result.Value);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateItemRequest? request,
        HttpContext http_context,
        UpdateItemHandler handler,
        IItemSearchIndexer search_indexer,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        if (!ApiConcurrency.TryReadIfMatch(
                http_context.Request,
                out var expected_version,
                out var if_match_error))
        {
            return if_match_error!;
        }

        var command = new UpdateItemCommand(
            id,
            request.Name ?? string.Empty,
            request.Description ?? string.Empty,
            request.Unit,
            request.MinimumStock,
            request.Barcode,
            request.Brand,
            request.ExpiryAlertDaysOverride,
            request.PurchasePrice,
            request.PurchaseDate,
            request.WarrantyUntil,
            request.SerialNumber,
            request.Tags,
            request.Notes,
            request.ExtraData,
            expected_version);

        var result = await handler.HandleAsync(command, cancellation_token);
        if (result.IsFailure)
        {
            return ApiProblemDetails.FromError(result.Error!);
        }

        await search_indexer.IndexItemAsync(id, cancellation_token);
        http_context.Response.Headers.ETag = ApiConcurrency.ToETag(result.Value);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext http_context,
        DeleteItemHandler handler,
        CancellationToken cancellation_token)
    {
        if (!ApiConcurrency.TryReadIfMatch(
                http_context.Request,
                out var expected_version,
                out var if_match_error))
        {
            return if_match_error!;
        }

        var result = await handler.HandleAsync(
            new DeleteItemCommand(id, expected_version),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> MoveAsync(
        Guid id,
        MoveItemRequest? request,
        MoveItemHandler handler,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var result = await handler.HandleAsync(
            new MoveItemCommand(id, request.DestinationSpaceId),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> AddStockAsync(
        Guid id,
        AddStockRequest? request,
        AddStockHandler handler,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var result = await handler.HandleAsync(
            new AddStockCommand(
                id,
                request.SpaceId,
                request.Quantity,
                request.ExpiryDate,
                request.Notes),
            cancellation_token);

        return result.IsSuccess
            ? ApiResults.Created(
                $"{ApiEndpoints.version_prefix}/items/{id}",
                result.Value)
            : ApiProblemDetails.FromError(result.Error!);
    }

    private static async Task<IResult> GetMovementsAsync(
        Guid id,
        GetMovementHistoryHandler handler,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new GetMovementHistoryQuery(id),
            cancellation_token);
        return ApiResults.FromResult(result);
    }
}
