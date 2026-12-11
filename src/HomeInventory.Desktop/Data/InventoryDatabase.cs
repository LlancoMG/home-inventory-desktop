using System.Globalization;
using System.IO;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Households;
using HomeInventory.Infrastructure.Assistant;
using HomeInventory.Infrastructure.Backup;
using HomeInventory.Infrastructure.Cloud;
using HomeInventory.Infrastructure.Hosting;
using HomeInventory.Infrastructure.Persistence;
using HomeInventory.Infrastructure.Security;
using HomeInventory.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Desktop.Data;

/// <summary>
/// Prepara la base local cifrada (SQLCipher) y expone una fábrica de contextos.
/// La clave maestra se protege con DPAPI; nunca se guarda en texto plano.
/// </summary>
public sealed class InventoryDatabase : IInventoryStore
{
    private const string database_file_name = "inventory.db";
    private const string household_file_name = "household.id";

    private readonly byte[] _master_key;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly string _connection_string;

    private InventoryDatabase(
        string data_directory,
        string database_path,
        Guid household_id,
        byte[] master_key,
        DbContextOptions<AppDbContext> options,
        string connection_string)
    {
        DataDirectory = data_directory;
        DatabasePath = database_path;
        LocalHouseholdId = household_id;
        _master_key = master_key;
        _options = options;
        _connection_string = connection_string;
    }

    public string DataDirectory { get; }

    /// <summary>Base local (SQLCipher). En modo nube queda sin uso hasta volver a local.</summary>
    public string DatabasePath { get; }

    public Guid HouseholdId => Cloud?.HouseholdId ?? LocalHouseholdId;

    public Guid LocalHouseholdId { get; private set; }

    public string AssistantDirectory => AssistantSettingsPaths.ForHousehold(DataDirectory, HouseholdId);

    /// <summary>Datos en PostgreSQL (T-15.03); <c>null</c> en modo local.</summary>
    public CloudInventoryStore? Cloud { get; private set; }

    public bool IsCloud => Cloud is not null;

    /// <summary>
    /// Resultado de la rotación de clave aplicada al iniciar, si había una.
    /// </summary>
    public KeyRotationOutcome KeyRotation { get; private init; } = new(KeyRotationStatus.NotRequested);

    /// <summary>
    /// Resultado de la restauración de un respaldo aplicada al iniciar, si había una.
    /// </summary>
    public RestoreOutcome Restore { get; private init; } = new(RestoreStatus.NotRequested);

    /// <summary>
    /// Vacía solo el grupo de conexiones de esta base. Es importante no usar
    /// <c>ClearAllPools</c>: en las pruebas hay varias bases abiertas a la vez y
    /// vaciar todos los grupos cerraba conexiones de otros tests en curso.
    /// </summary>
    public void ClearPool()
    {
        using var connection = new SqliteConnection(_connection_string);
        SqliteConnection.ClearPool(connection);
    }

    /// <param name="force_local">
    /// Abre la base local aunque esté elegida la nube (por ejemplo si el servidor
    /// no responde y el usuario decide trabajar con la copia local en esta sesión).
    /// </param>
    /// <exception cref="CloudUnavailableException">La nube está elegida y no responde.</exception>
    public static async Task<InventoryDatabase> InitializeAsync(
        string? data_directory = null,
        bool seed_demo_data = false,
        CancellationToken cancellation_token = default,
        bool force_local = false)
    {
        // SQLCipher se inicializa antes de abrir cualquier conexión.
        SQLitePCL.Batteries_V2.Init();

        var directory = data_directory ?? DesktopPaths.ResolveDataDirectory();
        Directory.CreateDirectory(directory);

        // Una restauración o una rotación pedidas (o cortadas) se aplican antes
        // de abrir la base. Primero la restauración: puede traer otra clave.
        var backup_service = new BackupService(directory, database_file_name);
        var restore = await backup_service.RunPendingRestoreAsync(cancellation_token);
        var key_rotation = await new MasterKeyRotation(directory, database_file_name)
            .RunPendingAsync(cancellation_token);
        if (key_rotation.Status == KeyRotationStatus.Rotated)
        {
            backup_service.MarkBackupDue();
        }

        var master_key_manager = new MasterKeyManager(directory);
        var master_key = master_key_manager.GetOrCreateMasterKey();
        var household_id = LoadOrCreateHouseholdId(directory);
        var database_path = Path.Combine(directory, database_file_name);

        var connection_string = new SqliteConnectionStringBuilder
        {
            DataSource = database_path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Password = Convert.ToBase64String(master_key),
            ForeignKeys = true
        }.ToString();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection_string)
            .Options;

        var location = force_local ? DataLocation.Local : new DataLocationStore(directory).Load();
        var cloud = location.IsCloud
            ? new CloudInventoryStore(location.Cloud!, directory, location.CloudHouseholdId!.Value)
            : null;

        var database = new InventoryDatabase(directory, database_path, household_id, master_key, options, connection_string)
        {
            KeyRotation = key_rotation,
            Restore = restore,
            Cloud = cloud
        };

        // La base local se mantiene al día también en modo nube: es el destino
        // si el usuario vuelve a local. Los datos de ejemplo solo van a una base nueva en local.
        await database.MigrateAndSeedAsync(seed_demo_data && cloud is null, cancellation_token);
        if (cloud is not null)
        {
            var prepared = await cloud.PrepareAsync(cancellation_token);
            if (prepared.IsFailure)
            {
                throw new CloudUnavailableException(prepared.Error!.Message);
            }

            await database.LeaveDeletedHouseholdAsync(local: false, cancellation_token);
        }

        return database;
    }

    public AppDbContext CreateContext(Guid? current_user_id = null) =>
        Cloud?.CreateContext(current_user_id) ?? CreateLocalContext(current_user_id);

    public IPhotoStorageService CreatePhotoStorageService() =>
        Cloud?.CreatePhotoStorageService() ?? new EncryptedPhotoStorageService(DataDirectory, _master_key);

    private AppDbContext CreateLocalContext(Guid? current_user_id = null) =>
        new(_options, LocalHouseholdId, current_user_id);

    /// <summary>Base local como origen o destino de una migración (sin auditoría ni roles).</summary>
    public MigrationEndpoint CreateLocalMigrationEndpoint()
    {
        var photos = new EncryptedPhotoStorageService(DataDirectory, _master_key);
        return new MigrationEndpoint(
            household_id => new AppDbContext(_options, household_id) { IsBulkImport = true },
            photos,
            photos);
    }

    /// <summary>
    /// Aparta la base local actual (se renombra, no se borra) y crea una vacía con
    /// el esquema al día, como destino de una migración desde la nube.
    /// </summary>
    /// <returns>Ruta de la base apartada.</returns>
    public async Task<string> ArchiveLocalDatabaseAsync(CancellationToken cancellation_token = default)
    {
        ClearPool();
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var archived_path = Path.Combine(DataDirectory, $"inventory.before-local-{stamp}.db");
        MoveDatabaseFiles(DatabasePath, archived_path);

        await using var db_context = CreateLocalContext();
        await db_context.Database.MigrateAsync(cancellation_token);
        return archived_path;
    }

    /// <summary>Deshace <see cref="ArchiveLocalDatabaseAsync"/> si la migración falló.</summary>
    public void RestoreArchivedLocalDatabase(string archived_path)
    {
        ClearPool();
        foreach (var suffix in database_file_suffixes)
        {
            if (File.Exists(DatabasePath + suffix))
            {
                File.Delete(DatabasePath + suffix);
            }
        }

        MoveDatabaseFiles(archived_path, DatabasePath);
    }

    /// <summary>Contexto sobre otro hogar de esta instalación (T-15.04), local o en la nube según el modo.</summary>
    public AppDbContext CreateContextForHousehold(Guid household_id, Guid? current_user_id = null) =>
        Cloud?.ForHousehold(household_id).CreateContext(current_user_id) ?? new AppDbContext(_options, household_id, current_user_id);

    /// <summary>
    /// Cambia el hogar activo y lo recuerda para el próximo inicio (T-15.04). Solo se
    /// llama sin sesión abierta o justo antes de reiniciar: los servicios ya creados
    /// siguen apuntando al hogar anterior.
    /// </summary>
    public void SwitchHousehold(Guid household_id)
    {
        if (household_id == Guid.Empty)
        {
            throw new ArgumentException("El hogar es obligatorio.", nameof(household_id));
        }

        if (Cloud is not null)
        {
            Cloud = Cloud.ForHousehold(household_id);
            new DataLocationStore(DataDirectory).Save(new DataLocation(DataLocationMode.Cloud, Cloud.Settings, household_id));
            return;
        }

        LocalHouseholdId = household_id;
        SaveLocalHouseholdId(household_id);
    }

    public void SaveLocalHouseholdId(Guid household_id) =>
        File.WriteAllText(
            Path.Combine(DataDirectory, household_file_name),
            household_id.ToString("D", CultureInfo.InvariantCulture));

    private static readonly string[] database_file_suffixes = [string.Empty, "-wal", "-shm"];

    private static void MoveDatabaseFiles(string from_path, string to_path)
    {
        foreach (var suffix in database_file_suffixes)
        {
            if (File.Exists(from_path + suffix))
            {
                File.Move(from_path + suffix, to_path + suffix);
            }
        }
    }

    private async Task MigrateAndSeedAsync(bool seed_demo_data, CancellationToken cancellation_token)
    {
        await using (var migration_context = CreateLocalContext())
        {
            await migration_context.Database.MigrateAsync(cancellation_token);
        }

        await LeaveDeletedHouseholdAsync(local: true, cancellation_token);
        await using var db_context = CreateLocalContext();

        var household = await db_context.Households.SingleOrDefaultAsync(cancellation_token);
        if (household is null)
        {
            var create_result = Household.Create(LocalHouseholdId, "Mi hogar");
            if (!create_result.IsSuccess)
            {
                throw new InvalidOperationException(create_result.Error!.Message);
            }

            db_context.Households.Add(create_result.Value!);
            await db_context.SaveChangesAsync(cancellation_token);
        }

        // Los ajustes del asistente de la versión sin hogares son del hogar más antiguo.
        var households = await db_context.Households
            .IgnoreQueryFilters()
            .Select(candidate => new { candidate.Id, candidate.CreatedAtUtc })
            .ToListAsync(cancellation_token);
        var oldest_household = households.OrderBy(candidate => candidate.CreatedAtUtc).First();
        AssistantSettingsPaths.MoveLegacyFiles(DataDirectory, oldest_household.Id);

        var seeder = new SystemCategorySeeder();
        await seeder.SeedAsync(db_context, cancellation_token);

        if (!seed_demo_data)
        {
            return;
        }

        var has_spaces = await db_context.Spaces.AnyAsync(cancellation_token);
        if (has_spaces)
        {
            return;
        }

        // Solo en el primer arranque: un conjunto pequeño permite probar
        // árbol, plano, búsqueda, lotes y vencimientos sin datos externos.
        var generator = new TestDataGenerator();
        await generator.GenerateAsync(
            db_context,
            new TestDataOptions(ItemCount: 24, Seed: 20261028, IndexInFts: true),
            cancellation_token);
    }

    /// <summary>
    /// Si el hogar recordado fue eliminado (T-15.04), abre el hogar activo más antiguo
    /// en su lugar. Si no queda ninguno activo, empieza uno nuevo.
    /// </summary>
    private async Task LeaveDeletedHouseholdAsync(bool local, CancellationToken cancellation_token)
    {
        // La base local se prepara también en modo nube (antes de abrir la nube).
        await using var db_context = local ? CreateLocalContext() : CreateContext();
        var active_id = local ? LocalHouseholdId : HouseholdId;
        var households = await db_context.Households
            .IgnoreQueryFilters()
            .Select(household => new { household.Id, household.CreatedAtUtc, household.DeletedAtUtc })
            .ToListAsync(cancellation_token);
        var active = households.SingleOrDefault(household => household.Id == active_id);
        if (active is null || active.DeletedAtUtc is null)
        {
            return;
        }

        var replacement = households
            .Where(household => household.DeletedAtUtc is null)
            .OrderBy(household => household.CreatedAtUtc)
            .FirstOrDefault();
        if (replacement is not null)
        {
            SwitchActive(local, replacement.Id);
            return;
        }

        // Ningún hogar activo: se empieza uno nuevo en lugar de reabrir el eliminado.
        SwitchActive(local, Guid.CreateVersion7());
    }

    private void SwitchActive(bool local, Guid household_id)
    {
        if (local)
        {
            LocalHouseholdId = household_id;
            SaveLocalHouseholdId(household_id);
            return;
        }

        SwitchHousehold(household_id);
    }

    private static Guid LoadOrCreateHouseholdId(string data_directory)
    {
        var household_path = Path.Combine(data_directory, household_file_name);
        if (File.Exists(household_path))
        {
            var stored_value = File.ReadAllText(household_path).Trim();
            if (!Guid.TryParse(stored_value, out var stored_id) || stored_id == Guid.Empty)
            {
                throw new InvalidOperationException(
                    $"El archivo {household_file_name} no contiene un identificador de hogar válido.");
            }

            return stored_id;
        }

        var household_id = Guid.CreateVersion7();
        File.WriteAllText(household_path, household_id.ToString("D", CultureInfo.InvariantCulture));
        return household_id;
    }
}
