using HomeInventory.Application.Common;
using HomeInventory.Application.Users;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Households;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeInventory.Api.Tests;

internal sealed class AuthTestHost : IAsyncDisposable
{
    private readonly ApiWebApplicationFactory _factory;
    private readonly SqliteConnection _connection;
    private readonly string _photo_directory;

    private AuthTestHost(
        ApiWebApplicationFactory factory,
        SqliteConnection connection,
        HttpClient client,
        Guid household_id,
        Guid user_id,
        Guid category_id,
        Guid space_id,
        string photo_directory,
        FakeBarcodeLookup barcode_lookup)
    {
        _factory = factory;
        _connection = connection;
        Client = client;
        HouseholdId = household_id;
        UserId = user_id;
        CategoryId = category_id;
        SpaceId = space_id;
        _photo_directory = photo_directory;
        BarcodeLookup = barcode_lookup;
    }

    public HttpClient Client { get; }

    public IServiceProvider Services => _factory.Services;

    public FakeBarcodeLookup BarcodeLookup { get; }

    public Guid HouseholdId { get; }

    public Guid UserId { get; }

    public Guid CategoryId { get; }

    public Guid SpaceId { get; }

    public static async Task<AuthTestHost> CreateAsync(
        FakeBarcodeLookup? barcode_lookup = null)
    {
        SQLitePCL.Batteries_V2.Init();
        var household_id = Guid.NewGuid();
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var password_hasher = new FakePasswordHasher();
        var photo_directory = Path.Combine(
            Path.GetTempPath(),
            "home-inventory-api-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(photo_directory);
        Guid user_id;
        Guid category_id;
        Guid space_id;

        await using (var setup = new AppDbContext(options, household_id))
        {
            await setup.Database.EnsureCreatedAsync();
            setup.Households.Add(Household.Create(household_id, "Mi hogar").Value!);
            var user = UserAccount.Create(
                household_id,
                "ana",
                "Ana",
                password_hasher.Hash("Password1"),
                clock.UtcNow).Value!;
            user_id = user.Id;
            setup.UserAccounts.Add(user);

            var category = Category.Create(
                household_id,
                "General",
                "box",
                "#4F8CFF",
                is_system: false,
                expiry_alert_days: 14).Value!;
            category_id = category.Id;
            setup.Categories.Add(category);

            var home = Space.Create(
                household_id,
                SpaceType.Home,
                "Casa",
                parent_type: null,
                parent_id: null).Value!;
            space_id = home.Id;
            setup.Spaces.Add(home);

            await setup.SaveChangesAsync();
        }

        barcode_lookup ??= new FakeBarcodeLookup().WithDefaults();
        var factory = new ApiWebApplicationFactory(
            household_id,
            options,
            clock,
            password_hasher,
            photo_directory,
            barcode_lookup);

        try
        {
            var client = factory.CreateClient();
            return new AuthTestHost(
                factory,
                connection,
                client,
                household_id,
                user_id,
                category_id,
                space_id,
                photo_directory,
                barcode_lookup);
        }
        catch
        {
            await factory.DisposeAsync();
            await connection.DisposeAsync();
            DeletePhotoDirectory(photo_directory);
            throw;
        }
    }

    public string CreateAccessToken(
        Guid household_id,
        Guid user_id,
        string username = "ana",
        string display_name = "Ana")
    {
        using var scope = _factory.Services.CreateScope();
        var issuer = scope.ServiceProvider.GetRequiredService<IAccessTokenIssuer>();
        return issuer.Issue(
            new UserAccountDto(user_id, household_id, username, display_name, null, null),
            DateTimeOffset.UtcNow).Token;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
        await _connection.DisposeAsync();
        DeletePhotoDirectory(_photo_directory);
    }

    private static void DeletePhotoDirectory(string photo_directory)
    {
        try
        {
            if (Directory.Exists(photo_directory))
            {
                Directory.Delete(photo_directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Windows puede tardar en liberar los archivos; el directorio temporal se limpia luego.
        }
        catch (UnauthorizedAccessException)
        {
            // Igual que el caso anterior: no debe hacer fallar la prueba.
        }
    }

    private sealed class FakePasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hash:{password}";

        public PasswordVerificationResult Verify(string password, string password_hash) =>
            password_hash == Hash(password)
                ? PasswordVerificationResult.Success
                : PasswordVerificationResult.Failed;
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTimeOffset utc_now)
        {
            UtcNow = utc_now;
        }

        public DateTimeOffset UtcNow { get; set; }
    }
}
