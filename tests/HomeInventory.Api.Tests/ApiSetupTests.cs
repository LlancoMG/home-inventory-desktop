using HomeInventory.Api;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace HomeInventory.Api.Tests;

public sealed class ApiSetupTests
{
    [Fact]
    public void AddHomeInventoryApi_AddsTraceIdentifierToProblemDetails()
    {
        var services = new ServiceCollection();
        services.AddHomeInventoryApi();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<ProblemDetailsOptions>>().Value;
        var http_context = new DefaultHttpContext
        {
            TraceIdentifier = "trace-123"
        };
        var problem = new ProblemDetails();

        options.CustomizeProblemDetails!(new ProblemDetailsContext
        {
            HttpContext = http_context,
            ProblemDetails = problem
        });

        Assert.Equal("trace-123", problem.Extensions["traceId"]);
    }
}
