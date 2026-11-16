using HomeInventory.Application.Barcodes;
using HomeInventory.Application.Common;
using HomeInventory.Application.Search;
using HomeInventory.Application.Users;
using HomeInventory.Infrastructure.Persistence;
using HomeInventory.Infrastructure.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeInventory.Api.Tests;

/// <summary>
/// Levanta la API con <see cref="WebApplicationFactory{TEntryPoint}"/> y
/// reemplaza las dependencias del host por una base SQLite en memoria, un reloj
/// fijo y fotos en un directorio temporal. Al usar <c>TestServer</c> no se abren
/// puertos y las pruebas pueden ejecutarse en paralelo.
/// </summary>
internal sealed class ApiWebApplicationFactory
    : WebApplicationFactory<HomeInventory.Api.TestHost.TestHostEntryPoint>
{
    private readonly Guid _household_id;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly IClock _clock;
    private readonly IPasswordHasher _password_hasher;
    private readonly string _photo_directory;
    private readonly IBarcodeLookup _barcode_lookup;

    public ApiWebApplicationFactory(
        Guid household_id,
        DbContextOptions<AppDbContext> options,
        IClock clock,
        IPasswordHasher password_hasher,
        string photo_directory,
        IBarcodeLookup barcode_lookup)
    {
        _household_id = household_id;
        _options = options;
        _clock = clock;
        _password_hasher = password_hasher;
        _photo_directory = photo_directory;
        _barcode_lookup = barcode_lookup;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("TestEndpoints", "true");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<IAppDbContext>();
            services.RemoveAll<ISearchService>();
            services.RemoveAll<IItemSearchIndexer>();
            services.RemoveAll<IClock>();
            services.RemoveAll<IPasswordHasher>();
            services.RemoveAll<IPhotoStorageService>();
            services.RemoveAll<IBarcodeLookup>();

            services.AddScoped(_ => new AppDbContext(_options, _household_id));
            services.AddScoped<IAppDbContext>(
                provider => provider.GetRequiredService<AppDbContext>());
            services.AddScoped<ISearchService>(
                provider => new Fts5SearchService(provider.GetRequiredService<AppDbContext>()));
            services.AddScoped<IItemSearchIndexer, ItemSearchIndexer>();
            services.AddSingleton<IClock>(_clock);
            services.AddSingleton<IPasswordHasher>(_password_hasher);
            services.AddSingleton<IPhotoStorageService>(
                new EncryptedPhotoStorageService(_photo_directory, new byte[32]));
            services.AddSingleton(_barcode_lookup);
        });
    }
}
