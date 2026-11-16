using System.Security.Claims;
using HomeInventory.Api;
using HomeInventory.Application.Search;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HomeInventory.Api.TestHost;

/// <summary>
/// Marcador usado por <c>WebApplicationFactory</c> para localizar este
/// ensamblado. El punto de entrada real es <see cref="Program"/>.
/// </summary>
public sealed class TestHostEntryPoint
{
}

/// <summary>
/// Host mínimo que usa <c>WebApplicationFactory</c> en las pruebas de
/// integración. Registra la API y la autenticación; cada prueba reemplaza la
/// base, el reloj, las fotos y el indexador por dobles en memoria.
/// </summary>
public static class Program
{
    public const string signing_key = "test-signing-key-with-at-least-32-bytes";

    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddHomeInventoryApi();
        builder.Services.AddHomeInventoryAuthentication(new JwtOptions
        {
            Issuer = "HomeInventory.Tests",
            Audience = "HomeInventory.Tests",
            SigningKey = signing_key
        });

        if (builder.Configuration.GetValue<bool>("ContractExport"))
        {
            // El generador de OpenAPI solo necesita que el servicio exista para
            // inferir los parámetros; el host de exportación no ejecuta endpoints.
            builder.Services.AddScoped<IItemSearchIndexer>(_ =>
                throw new InvalidOperationException(
                    "El host de exportación no ejecuta endpoints de negocio."));
        }

        var app = builder.Build();
        app.UseHomeInventoryApi();

        if (app.Configuration.GetValue<bool>("TestEndpoints"))
        {
            app.MapGet(
                    "/test/protected",
                    (ClaimsPrincipal user) => TypedResults.Ok(new
                    {
                        userId = user.FindFirst("sub")?.Value
                    }))
                .RequireAuthorization();
        }

        app.Run();
    }
}
