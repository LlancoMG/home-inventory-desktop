using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace HomeInventory.Api;

/// <summary>
/// Configuración compartida por el host de escritorio y el futuro servidor.
/// La API es una biblioteca: quien la hospeda decide el puerto y el ciclo de vida.
/// </summary>
public static class ApiSetup
{
    public static IServiceCollection AddHomeInventoryApi(this IServiceCollection services)
    {
        services.AddOpenApi(ApiEndpoints.version);
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(
                new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        });
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
            };
        });
        services.AddHomeInventoryBusinessEndpoints();

        return services;
    }

    public static WebApplication UseHomeInventoryApi(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages(async context =>
        {
            var problem = ApiProblemDetails.FromStatusCode(
                context.HttpContext.Response.StatusCode,
                context.HttpContext.Request.Path.ToString());
            await problem.ExecuteAsync(context.HttpContext);
        });

        if (app.Services.GetService<ApiAuthenticationRegistration>() is not null)
        {
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseRateLimiter();
        }

        app.MapOpenApi(ApiEndpoints.open_api_pattern);
        app.MapHomeInventoryApi();
        return app;
    }
}
