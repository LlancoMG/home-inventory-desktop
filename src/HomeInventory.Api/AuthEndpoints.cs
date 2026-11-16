using HomeInventory.Application.Users;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup(ApiEndpoints.auth_prefix);

        auth.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting(ApiEndpoints.auth_rate_limit_policy)
            .Produces<AuthSessionDto>(StatusCodes.Status200OK)
            .WithName("Login")
            .WithTags("Autenticación");

        auth.MapPost("/refresh", RefreshAsync)
            .AllowAnonymous()
            .RequireRateLimiting(ApiEndpoints.auth_rate_limit_policy)
            .Produces<AuthSessionDto>(StatusCodes.Status200OK)
            .WithName("RefreshSession")
            .WithTags("Autenticación");

        auth.MapPost("/logout", LogoutAsync)
            .AllowAnonymous()
            .RequireRateLimiting(ApiEndpoints.auth_rate_limit_policy)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("Logout")
            .WithTags("Autenticación");

        return auth;
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest? request,
        LoginHandler login_handler,
        AuthSessionService auth_session_service,
        CancellationToken cancellation_token)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.Username) ||
            string.IsNullOrEmpty(request.Password))
        {
            return ApiProblemDetails.FromError(UserErrors.InvalidCredentials);
        }

        var login_result = await login_handler.HandleAsync(
            new LoginCommand(request.Username, request.Password),
            cancellation_token);
        if (login_result.IsFailure)
        {
            return ApiProblemDetails.FromError(login_result.Error!);
        }

        var session_result = await auth_session_service.CreateSessionAsync(
            login_result.Value!,
            cancellation_token);
        return session_result.IsSuccess
            ? TypedResults.Ok(session_result.Value)
            : ApiProblemDetails.FromError(session_result.Error!);
    }

    private static async Task<IResult> RefreshAsync(
        RefreshTokenRequest? request,
        AuthSessionService auth_session_service,
        CancellationToken cancellation_token)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return ApiProblemDetails.FromError(AuthErrors.RefreshTokenRequired);
        }

        var result = await auth_session_service.RefreshAsync(
            request.RefreshToken,
            cancellation_token);
        return result.IsSuccess
            ? TypedResults.Ok(result.Value)
            : ApiProblemDetails.FromError(result.Error!);
    }

    private static async Task<IResult> LogoutAsync(
        LogoutRequest? request,
        AuthSessionService auth_session_service,
        CancellationToken cancellation_token)
    {
        if (request is not null && !string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            await auth_session_service.RevokeAsync(request.RefreshToken, cancellation_token);
        }

        return TypedResults.NoContent();
    }
}
