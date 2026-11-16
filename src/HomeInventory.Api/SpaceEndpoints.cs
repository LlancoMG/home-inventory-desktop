using HomeInventory.Application.Spaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class SpaceEndpoints
{
    public static RouteGroupBuilder MapSpaceEndpoints(this RouteGroupBuilder api)
    {
        var spaces = api.MapGroup("/spaces")
            .RequireAuthorization()
            .AddEndpointFilter<HouseholdAccessFilter>();

        spaces.MapGet("/tree", GetTreeAsync)
            .WithName("GetSpaceTree")
            .WithTags("Espacios")
            .Produces<IReadOnlyList<SpaceTreeItemDto>>();

        spaces.MapGet("/layout", GetLayoutAsync)
            .WithName("GetSpaceLayout")
            .WithTags("Espacios")
            .Produces<IReadOnlyList<SpaceLayoutItemDto>>();

        spaces.MapGet("/{id:guid}", GetContentsAsync)
            .WithName("GetSpaceContents")
            .WithTags("Espacios")
            .Produces<SpaceContentsDto>();

        spaces.MapPost("", CreateAsync)
            .WithName("CreateSpace")
            .WithTags("Espacios")
            .Produces<CreatedResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        spaces.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateSpace")
            .WithTags("Espacios")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        spaces.MapPost("/{id:guid}/move", MoveAsync)
            .WithName("MoveSpace")
            .WithTags("Espacios")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        spaces.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteSpace")
            .WithTags("Espacios")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return spaces;
    }

    private static async Task<IResult> GetTreeAsync(
        Guid? rootSpaceId,
        GetSpaceTreeHandler handler,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new GetSpaceTreeQuery(rootSpaceId),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> GetLayoutAsync(
        Guid? rootSpaceId,
        GetSpaceLayoutHandler handler,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new GetSpaceLayoutQuery(rootSpaceId),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> GetContentsAsync(
        Guid id,
        GetSpaceContentsHandler handler,
        HttpContext http_context,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new GetSpaceContentsQuery(id),
            cancellation_token);

        if (result.IsSuccess)
        {
            http_context.Response.Headers.ETag =
                ApiConcurrency.ToETag(result.Value!.Space.Version);
        }

        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> CreateAsync(
        CreateSpaceRequest? request,
        CreateSpaceHandler handler,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var command = new CreateSpaceCommand(
            request.Type,
            request.Name ?? string.Empty,
            request.ParentId,
            request.Description,
            request.PositionX,
            request.PositionY,
            request.PositionZ,
            request.Width,
            request.Height,
            request.Depth,
            request.RotationYDegrees,
            request.Color,
            request.SortOrder,
            request.ShapeKind,
            request.ShapePoints);

        var result = await handler.HandleAsync(command, cancellation_token);
        return result.IsSuccess
            ? ApiResults.Created(
                $"{ApiEndpoints.version_prefix}/spaces/{result.Value}",
                result.Value)
            : ApiProblemDetails.FromError(result.Error!);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateSpaceRequest? request,
        HttpContext http_context,
        UpdateSpaceHandler handler,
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

        var command = new UpdateSpaceCommand(
            id,
            request.Name ?? string.Empty,
            request.Description,
            request.PositionX,
            request.PositionY,
            request.PositionZ,
            request.Width,
            request.Height,
            request.Depth,
            request.RotationYDegrees,
            request.Color,
            request.SortOrder,
            expected_version,
            request.ShapeKind,
            request.ShapePoints);

        var result = await handler.HandleAsync(command, cancellation_token);
        if (result.IsFailure)
        {
            return ApiProblemDetails.FromError(result.Error!);
        }

        http_context.Response.Headers.ETag = ApiConcurrency.ToETag(result.Value);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> MoveAsync(
        Guid id,
        MoveSpaceRequest? request,
        HttpContext http_context,
        MoveSpaceHandler handler,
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

        var result = await handler.HandleAsync(
            new MoveSpaceCommand(id, request.NewParentId, expected_version),
            cancellation_token);
        if (result.IsFailure)
        {
            return ApiProblemDetails.FromError(result.Error!);
        }

        http_context.Response.Headers.ETag = ApiConcurrency.ToETag(result.Value);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        bool? cascade,
        HttpContext http_context,
        DeleteSpaceHandler handler,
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
            new DeleteSpaceCommand(id, cascade ?? false, expected_version),
            cancellation_token);
        return ApiResults.FromResult(result);
    }
}
