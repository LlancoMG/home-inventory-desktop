using HomeInventory.Application.Categories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class CategoryEndpoints
{
    public static RouteGroupBuilder MapCategoryEndpoints(this RouteGroupBuilder api)
    {
        var categories = api.MapGroup("/categories")
            .RequireAuthorization()
            .AddEndpointFilter<HouseholdAccessFilter>();

        categories.MapGet("", ListAsync)
            .WithName("ListCategories")
            .WithTags("Categorías")
            .Produces<IReadOnlyList<CategoryDto>>();

        categories.MapPost("", CreateAsync)
            .WithName("CreateCategory")
            .WithTags("Categorías")
            .Produces<CreatedResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return categories;
    }

    private static async Task<IResult> ListAsync(
        ListCategoriesHandler handler,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new ListCategoriesQuery(),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> CreateAsync(
        CreateCategoryRequest? request,
        CreateCategoryHandler handler,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var result = await handler.HandleAsync(
            new CreateCategoryCommand(
                request.Name ?? string.Empty,
                request.Icon,
                request.Color,
                request.ExpiryAlertDays),
            cancellation_token);

        return result.IsSuccess
            ? ApiResults.Created(
                $"{ApiEndpoints.version_prefix}/categories/{result.Value}",
                result.Value)
            : ApiProblemDetails.FromError(result.Error!);
    }
}
