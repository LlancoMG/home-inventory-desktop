using System.Net.Http;
using HomeInventory.Api;
using HomeInventory.Api.Notifications;
using HomeInventory.Application.Barcodes;
using HomeInventory.Application.Common;
using HomeInventory.Application.Search;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Data;
using HomeInventory.Infrastructure.Barcodes;
using HomeInventory.Infrastructure.Persistence;
using HomeInventory.Infrastructure.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Opciones de red del servidor local. El puerto se puede cambiar con la
/// variable de entorno <c>HOMEINVENTORY_API_PORT</c>.
/// </summary>
public sealed record ApiHostOptions(int Port = ApiHostOptions.default_port, string BindAddress = "0.0.0.0")
{
    public const int default_port = 5080;

    public string Url => $"http://{BindAddress}:{Port}";

    public static ApiHostOptions FromEnvironment()
    {
        var port_text = Environment.GetEnvironmentVariable("HOMEINVENTORY_API_PORT");
        var port = int.TryParse(port_text, out var parsed) && parsed is > 0 and <= 65535
            ? parsed
            : default_port;
        return new ApiHostOptions(port);
    }
}

/// <summary>
/// Hospeda la biblioteca <c>HomeInventory.Api</c> con Kestrel dentro del proceso
/// de escritorio. La base cifrada y el almacenamiento de fotos son los mismos
/// que usa la interfaz; la API solo agrega la capa HTTP.
/// </summary>
public sealed class ApiHostService : IAsyncDisposable
{
    private readonly InventoryDatabase _database;
    private readonly JwtSigningKeyProvider _signing_key_provider;

    private WebApplication? _app;

    public ApiHostService(InventoryDatabase database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _signing_key_provider = new JwtSigningKeyProvider(database.DataDirectory);
    }

    public bool IsRunning => _app is not null;

    public string? BaseAddress { get; private set; }

    public int? Port { get; private set; }

    public async Task StartAsync(
        ApiHostOptions? options = null,
        CancellationToken cancellation_token = default)
    {
        if (_app is not null)
        {
            return;
        }

        var host_options = options ?? ApiHostOptions.FromEnvironment();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            ApplicationName = typeof(ApiHostService).Assembly.GetName().Name
        });
        builder.WebHost.UseUrls(host_options.Url);

        builder.Services.AddSingleton(_database);
        builder.Services.AddScoped<AppDbContext>(CreateDbContext);
        builder.Services.AddScoped<IAppDbContext>(
            provider => provider.GetRequiredService<AppDbContext>());
        builder.Services.AddScoped<ISearchService>(
            provider => new Fts5SearchService(provider.GetRequiredService<AppDbContext>()));
        builder.Services.AddScoped<IItemSearchIndexer, ItemSearchIndexer>();
        builder.Services.AddSingleton(_database.CreatePhotoStorageService());
        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        builder.Services.AddSingleton<IBarcodeLookup>(provider =>
        {
            var http_client = new HttpClient
            {
                BaseAddress = new Uri(OpenFoodFactsBarcodeLookup.base_address),
                Timeout = TimeSpan.FromSeconds(10)
            };
            http_client.DefaultRequestHeaders.UserAgent.ParseAdd(
                OpenFoodFactsBarcodeLookup.user_agent);
            return new CachedBarcodeLookup(
                new OpenFoodFactsBarcodeLookup(http_client),
                provider.GetRequiredService<IClock>());
        });

        builder.Services.AddHomeInventoryApi();
        builder.Services.AddHomeInventoryAlertEvaluation();
        builder.Services.AddHomeInventoryAuthentication(new JwtOptions
        {
            Issuer = "HomeInventory.Desktop",
            Audience = "HomeInventory.Mobile",
            SigningKey = _signing_key_provider.GetOrCreateSigningKey()
        });

        var app = builder.Build();
        app.UseHomeInventoryApi();

        try
        {
            await app.StartAsync(cancellation_token);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        _app = app;
        BaseAddress = ResolveBaseAddress(app, host_options.Url);
        Port = new Uri(BaseAddress).Port;
    }

    public async Task StopAsync(CancellationToken cancellation_token = default)
    {
        var app = _app;
        if (app is null)
        {
            return;
        }

        _app = null;
        try
        {
            await app.StopAsync(cancellation_token).ConfigureAwait(false);
        }
        finally
        {
            await app.DisposeAsync().ConfigureAwait(false);
            BaseAddress = null;
            Port = null;
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private AppDbContext CreateDbContext(IServiceProvider provider)
    {
        var current_user = provider.GetService<ICurrentUser>();
        var user_id = current_user is not null && current_user.UserId != Guid.Empty
            ? current_user.UserId
            : (Guid?)null;
        return _database.CreateContext(user_id);
    }

    private static string ResolveBaseAddress(WebApplication app, string fallback_url)
    {
        var addresses = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()?
            .Addresses;

        return addresses?.FirstOrDefault() ?? fallback_url;
    }
}
