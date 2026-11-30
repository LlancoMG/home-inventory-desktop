using HomeInventory.Application.Loans;
using HomeInventory.Domain.Loans;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class LoanEndpoints
{
    public static RouteGroupBuilder MapLoanEndpoints(this RouteGroupBuilder api)
    {
        var loans = api.MapGroup("/loans")
            .RequireAuthorization()
            .AddEndpointFilter<HouseholdAccessFilter>();

        loans.MapGet("", ListAsync)
            .WithName("ListLoans")
            .WithTags("Préstamos")
            .Produces<IReadOnlyList<LoanDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        loans.MapPost("", CreateAsync)
            .WithName("LendItem")
            .WithTags("Préstamos")
            .Produces<CreatedResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        loans.MapPost("/{id:guid}/return", ReturnAsync)
            .WithName("ReturnLoan")
            .WithTags("Préstamos")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return loans;
    }

    private static async Task<IResult> ListAsync(
        string? status,
        ListLoansHandler handler,
        CancellationToken cancellation_token)
    {
        LoanStatus? status_filter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<LoanStatus>(status, ignoreCase: true, out var parsed_status))
            {
                return ApiProblemDetails.FromError(ApiErrors.InvalidLoanStatus);
            }

            status_filter = parsed_status;
        }

        var result = await handler.HandleAsync(
            new ListLoansQuery(status_filter),
            cancellation_token);
        return ApiResults.FromResult(result);
    }

    private static async Task<IResult> CreateAsync(
        CreateLoanRequest? request,
        LendItemHandler handler,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var result = await handler.HandleAsync(
            new LendItemCommand(
                request.LotId,
                request.ContactId,
                request.Quantity,
                request.ExpectedReturnDate,
                request.Notes),
            cancellation_token);

        return result.IsSuccess
            ? ApiResults.Created(
                $"{ApiEndpoints.version_prefix}/loans/{result.Value}",
                result.Value)
            : ApiProblemDetails.FromError(result.Error!);
    }

    private static async Task<IResult> ReturnAsync(
        Guid id,
        ReturnLoanRequest? request,
        ReturnLoanHandler handler,
        CancellationToken cancellation_token)
    {
        if (request is null)
        {
            return ApiResults.InvalidBody();
        }

        var result = await handler.HandleAsync(
            new ReturnLoanCommand(id, request.DestinationSpaceId),
            cancellation_token);
        return result.IsSuccess
            ? TypedResults.NoContent()
            : ApiProblemDetails.FromError(result.Error!);
    }
}
