using System.Globalization;
using System.IO;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Households;
using HomeInventory.Infrastructure.Backup;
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
public sealed class InventoryDatabase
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
        HouseholdId = household_id;
        _master_key = master_key;
        _options = options;
        _connection_string = connection_string;
    }

    public string DataDirectory { get; }

    public string DatabasePath { get; }

    public Guid HouseholdId { get; }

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

    public static async Task<InventoryDatabase> InitializeAsync(
        string? data_directory = null,
        bool seed_demo_data = true,
        CancellationToken cancellation_token = default)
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

        var database = new InventoryDatabase(directory, database_path, household_id, master_key, options, connection_string)
        {
            KeyRotation = key_rotation,
            Restore = restore
        };
        await database.MigrateAndSeedAsync(seed_demo_data, cancellation_token);
        return database;
    }

    public AppDbContext CreateContext(Guid? current_user_id = null) =>
        new(_options, HouseholdId, current_user_id);

    public IPhotoStorageService CreatePhotoStorageService() =>
        new EncryptedPhotoStorageService(DataDirectory, _master_key);

    private async Task MigrateAndSeedAsync(bool seed_demo_data, CancellationToken cancellation_token)
    {
        await using var db_context = CreateContext();
        await db_context.Database.MigrateAsync(cancellation_token);

        var household = await db_context.Households.SingleOrDefaultAsync(cancellation_token);
        if (household is null)
        {
            var create_result = Household.Create(HouseholdId, "Mi hogar");
            if (!create_result.IsSuccess)
            {
                throw new InvalidOperationException(create_result.Error!.Message);
            }

            db_context.Households.Add(create_result.Value!);
            await db_context.SaveChangesAsync(cancellation_token);
        }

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
