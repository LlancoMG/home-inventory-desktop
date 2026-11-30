using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace HomeInventory.Api;

public static class ApiEndpoints
{
    public const string version = "v1";
    public const string version_prefix = "/api/" + version;
    public const string health = "/health";
    public const string auth_prefix = "/auth";
    public const string auth_rate_limit_policy = "auth";
    public const string open_api_pattern = "/openapi/{documentName}.json";

    public static IEndpointRouteBuilder MapHomeInventoryApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup(version_prefix);

        api.MapGet(health, () => TypedResults.Ok(new HealthResponse("ok")))
            .WithName("GetHealth")
            .WithTags("Salud")
            .AllowAnonymous();

        if (endpoints.ServiceProvider.GetService<ApiAuthenticationRegistration>() is not null)
        {
            api.MapAuthEndpoints();
            api.MapSpaceEndpoints();
            api.MapCategoryEndpoints();
            api.MapItemEndpoints();
            api.MapStockEndpoints();
            api.MapAttachmentEndpoints();
            api.MapLookupEndpoints();
            api.MapLoanEndpoints();
            api.MapNotificationEndpoints();
        }

        return endpoints;
    }
}

public sealed record HealthResponse(string Status);
