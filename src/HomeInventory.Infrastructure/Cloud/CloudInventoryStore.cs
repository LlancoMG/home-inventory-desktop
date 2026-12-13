using HomeInventory.Application.Common;
using HomeInventory.Infrastructure.Assistant;
using HomeInventory.Infrastructure.Hosting;
using HomeInventory.Infrastructure.Persistence;
using HomeInventory.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HomeInventory.Infrastructure.Cloud;

/// <summary>
/// Datos del inventario en PostgreSQL (modo nube, T-15.03). Lo usan la app de
/// escritorio cuando el usuario eligió la nube y el servidor Docker.
/// </summary>
public sealed class CloudInventoryStore : IInventoryStore
{
    private readonly DbContextOptions<PostgresAppDbContext> _options;
    private readonly string _connection_string;
    private readonly byte[] _data_key;

    public CloudInventoryStore(CloudConnectionSettings settings, string data_directory, Guid household_id)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(data_directory);
        Settings = settings;
        DataDirectory = data_directory;
        HouseholdId = household_id;
        _connection_string = settings.BuildConnectionString();
        _options = PostgresAppDbContext.BuildOptions(_connection_string);
        _data_key = settings.DataKey;
    }

    public CloudConnectionSettings Settings { get; }

    public string DataDirectory { get; }

    public Guid HouseholdId { get; }

    public string AssistantDirectory => AssistantSettingsPaths.ForHousehold(DataDirectory, HouseholdId);

    public AppDbContext CreateContext(Guid? current_user_id = null) =>
        new PostgresAppDbContext(_options, HouseholdId, current_user_id);

    public IPhotoStorageService CreatePhotoStorageService() =>
        new DatabasePhotoStorageService(CreateConnection, _data_key);

    public MigrationEndpoint CreateMigrationEndpoint()
    {
        var photos = new DatabasePhotoStorageService(CreateConnection, _data_key);
        return new MigrationEndpoint(
            household_id => new PostgresAppDbContext(_options, household_id) { IsBulkImport = true },
            photos,
            photos);
    }

    public CloudSettingsStore CreateSettingsStore() => new(CreateConnection, _data_key);

    public CloudInventoryStore ForHousehold(Guid household_id) => new(Settings, DataDirectory, household_id);

    public NpgsqlConnection CreateConnection() => new(_connection_string);

    /// <summary>
    /// Aplica las migraciones pendientes y verifica la clave de datos. Devuelve
    /// un error claro si no hay conexión o si la clave no es la de esta base.
    /// </summary>
    public async Task<Result> PrepareAsync(CancellationToken cancellation_token = default)
    {
        // Sin este control, Npgsql informa el archivo faltante como un fallo de
        // conexión y el usuario busca el problema en el servidor.
        if (Settings.RootCertificatePath is { Length: > 0 } certificate_path && !File.Exists(certificate_path))
        {
            return Result.Failure(CloudErrors.CertificateMissingAt(certificate_path));
        }

        try
        {
            await using (var db_context = CreateContext())
            {
                await db_context.Database.MigrateAsync(cancellation_token);
            }

            var settings = CreateSettingsStore();
            if (!await settings.VerifyOrInitializeKeyAsync(cancellation_token))
            {
                return Result.Failure(CloudErrors.WrongDataKey);
            }

            await settings.MoveLegacyAssistantSettingsAsync(cancellation_token);
            return Result.Success();
        }
        catch (Exception exception) when (exception is NpgsqlException or TimeoutException or InvalidOperationException)
        {
            return Result.Failure(CloudErrors.ConnectionFailed);
        }
    }

    /// <summary>Hogares guardados en la nube (incluye los de otras cuentas).</summary>
    public async Task<IReadOnlyList<Guid>> ListHouseholdIdsAsync(CancellationToken cancellation_token = default)
    {
        await using var db_context = CreateContext();
        return await db_context.Households
            .IgnoreQueryFilters()
            .Where(household => household.DeletedAtUtc == null)
            .OrderBy(household => household.CreatedAtUtc)
            .Select(household => household.Id)
            .ToListAsync(cancellation_token);
    }
}
