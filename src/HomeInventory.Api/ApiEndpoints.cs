using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class ApiEndpoints
{
    public static IEndpointRouteBuilder MapHomeInventoryApi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok" }));
        return endpoints;
    }
}
