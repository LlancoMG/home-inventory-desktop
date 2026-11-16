using System.Net;
using HomeInventory.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace HomeInventory.Api.Tests;

public sealed class ApiEndpointsTests
{
    [Fact]
    public async Task UseHomeInventoryApi_MapsVersionedHealthAndOpenApiRoutes()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddHomeInventoryApi();
        await using var app = builder.Build();

        app.UseHomeInventoryApi();

        var route_patterns = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText)
            .Where(pattern => pattern is not null)
            .ToList();

        Assert.Contains("/api/v1/health", route_patterns);
        Assert.Contains("/openapi/{documentName}.json", route_patterns);
    }

    [Fact]
    public async Task Host_ReturnsHealthOpenApiAndProblemDetails()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddHomeInventoryApi();
        await using var app = builder.Build();
        app.UseHomeInventoryApi();
        await app.StartAsync();
        using var client = app.GetTestClient();

        var health = await client.GetAsync("/api/v1/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Contains("\"status\":\"ok\"", await health.Content.ReadAsStringAsync());

        var openapi = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openapi.StatusCode);
        Assert.Contains("/api/v1/health", await openapi.Content.ReadAsStringAsync());

        var missing = await client.GetAsync("/api/v1/no-existe");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"code\":\"Http.404\"", await missing.Content.ReadAsStringAsync());
    }
}
