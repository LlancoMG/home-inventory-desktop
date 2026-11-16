using HomeInventory.Application.Common;
using Microsoft.AspNetCore.Http;

namespace HomeInventory.Api;

internal static class ApiResults
{
    public static IResult FromResult(Result result) =>
        result.IsSuccess
            ? TypedResults.NoContent()
            : ApiProblemDetails.FromError(result.Error!);

    public static IResult FromResult<T>(Result<T> result) =>
        result.IsSuccess
            ? TypedResults.Ok(result.Value)
            : ApiProblemDetails.FromError(result.Error!);

    public static IResult InvalidBody() =>
        ApiProblemDetails.FromError(ApiErrors.InvalidBody);

    public static IResult Created(string location, Guid id) =>
        TypedResults.Created(location, new CreatedResponse(id));
}
