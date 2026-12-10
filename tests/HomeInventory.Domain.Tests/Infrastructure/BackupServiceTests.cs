using System.IO.Compression;
using HomeInventory.Infrastructure.Backup;
using HomeInventory.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class BackupServiceTests : IDisposable
{
    private readonly string _data_directory;
    private readonly string _database_path;
    private DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    static BackupServiceTests()
    {
        SQLitePCL.Batteries_V2.Init();
    }

    public BackupServiceTests()
    {
        _data_directory = Path.Combine(Path.GetTempPath(), $"home-inventory-backup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_data_directory);
        _database_path = Path.Combine(_data_directory, "inventory.db");
    }

    private BackupService CreateService() => new(_data_directory, utc_now: () => _now);

    [Fact]
    public async Task CreateBackupAsync_WritesVerifiedZipWithDatabasePhotosAndManifest()
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(key, "Leche");
        WritePhoto("foto", [1, 2, 3], key);
        File.WriteAllText(Path.Combine(_data_directory, "household.id"), Guid.NewGuid().ToString());
        var service = CreateService();

        var result = await service.CreateBackupAsync();

        Assert.True(result.Verification.IsValid, result.Verification.Message);
        Assert.Equal(1, result.Backup.PhotoCount);
        Assert.StartsWith(service.DefaultDestinationDirectory, result.Backup.Path);
        using var archive = ZipFile.OpenRead(result.Backup.Path);
        Assert.NotNull(archive.GetEntry("inventory.db"));
        Assert.NotNull(archive.GetEntry("household.id"));
        Assert.NotNull(archive.GetEntry("photos/foto.enc"));
        Assert.NotNull(archive.GetEntry("manifest.json"));
        Assert.Equal(_now, service.LoadSettings().LastBackupAtUtc);
        Assert.Null(service.LoadSettings().LastError);
        Assert.Empty(Directory.GetFiles(service.DefaultDestinationDirectory, "*.partial"));
    }

    [Fact]
    public async Task CreateBackupAsync_KeepsOnlyTheNewestSeven()
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(key, "Arroz");
        var service = CreateService();

        var deleted = 0;
        for (var index = 0; index < 9; index++)
        {
            _now = _now.AddDays(1);
            deleted += (await service.CreateBackupAsync()).DeletedOldBackups;
        }

        var backups = service.ListBackups();
        Assert.Equal(BackupService.keep_count, backups.Count);
        Assert.Equal(2, deleted);
        Assert.Equal(_now, backups[0].CreatedAtUtc);
    }

    [Fact]
    public async Task AutomaticBackup_RunsOnlyWhenDueAndEnabled()
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(key, "Sal");
        var service = CreateService();

        var first = await service.RunAutomaticIfDueAsync();
        _now = _now.AddHours(5);
        var too_soon = await service.RunAutomaticIfDueAsync();
        _now = _now.AddDays(1);
        service.SaveSettings(null, is_automatic: false);
        var disabled = await service.RunAutomaticIfDueAsync();
        service.SaveSettings(null, is_automatic: true);
        var due = await service.RunAutomaticIfDueAsync();

        Assert.NotNull(first);
        Assert.Null(too_soon);
        Assert.Null(disabled);
        Assert.NotNull(due);
    }

    [Fact]
    public async Task SaveSettings_CustomDestination_IsUsedForBackups()
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(key, "Té");
        var external = Path.Combine(_data_directory, "externo");
        var service = CreateService();

        service.SaveSettings(external, is_automatic: true);
        var result = await service.CreateBackupAsync();

        Assert.Equal(external, service.DestinationDirectory);
        Assert.StartsWith(external, result.Backup.Path);
        Assert.Single(service.ListBackups());
    }

    [Fact]
    public async Task VerifyAsync_DamagedPhoto_IsReported()
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(key, "Fideos");
        WritePhoto("foto", [9, 9, 9], key);
        var service = CreateService();
        var backup = (await service.CreateBackupAsync()).Backup;
        using (var archive = ZipFile.Open(backup.Path, ZipArchiveMode.Update))
        {
            archive.GetEntry("photos/foto.enc")!.Delete();
            using var stream = archive.CreateEntry("photos/foto.enc").Open();
            stream.Write([0, 0, 0]);
        }

        var verification = await service.VerifyAsync(backup.Path);

        Assert.False(verification.IsValid);
        Assert.Contains("dañado", verification.Message);
    }

    [Fact]
    public async Task VerifyAsync_OtherKey_RequiresItsRecoveryKey()
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        var recovery_key = Convert.ToBase64String(key);
        CreateDatabase(key, "Yerba");
        var backup = (await CreateService().CreateBackupAsync()).Backup;
        var other_directory = Path.Combine(_data_directory, "otra-pc");
        var other_service = new BackupService(other_directory, utc_now: () => _now);

        var without_key = await other_service.VerifyAsync(backup.Path);
        var with_key = await other_service.VerifyAsync(backup.Path, recovery_key);
        var invalid_key = await other_service.VerifyAsync(backup.Path, "no-es-base64");
        var short_key = await other_service.VerifyAsync(backup.Path, Convert.ToBase64String([1, 2]));

        Assert.False(without_key.IsSameKey);
        Assert.Contains("otra clave", without_key.Message);
        Assert.True(with_key.IsValid, with_key.Message);
        Assert.False(invalid_key.IsValid);
        Assert.False(short_key.IsValid);
    }

    [Fact]
    public async Task VerifyAsync_NotABackup_IsInvalid()
    {
        new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        var fake = Path.Combine(_data_directory, "falso.zip");
        File.WriteAllBytes(fake, [1, 2, 3]);
        var service = CreateService();

        Assert.False((await service.VerifyAsync(fake)).IsValid);
        Assert.False((await service.VerifyAsync(Path.Combine(_data_directory, "no-existe.zip"))).IsValid);
    }

    [Fact]
    public async Task RestoreRoundTrip_ReplacesDataAndKeepsSafetyCopy()
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(key, "Original");
        WritePhoto("vieja", [1], key);
        var service = CreateService();
        var backup = (await service.CreateBackupAsync()).Backup;

        // Cambios posteriores que la restauración debe deshacer.
        Execute(key, "UPDATE items SET name = 'Cambiado';");
        File.Delete(Path.Combine(_data_directory, "photos", "vieja.enc"));
        WritePhoto("nueva", [2], key);

        var request = await service.RequestRestoreAsync(backup.Path);
        Assert.True(request.IsValid, request.Message);
        Assert.True(service.IsRestorePending);
        _now = _now.AddMinutes(1);

        var outcome = await new BackupService(_data_directory, utc_now: () => _now).RunPendingRestoreAsync();

        Assert.Equal(RestoreStatus.Restored, outcome.Status);
        Assert.False(service.IsRestorePending);
        Assert.Equal("Original", ReadName(key));
        Assert.True(File.Exists(Path.Combine(_data_directory, "photos", "vieja.enc")));
        Assert.False(File.Exists(Path.Combine(_data_directory, "photos", "nueva.enc")));
        Assert.NotNull(outcome.SafetyCopyPath);
        Assert.True(File.Exists(outcome.SafetyCopyPath));
        Assert.False(Directory.Exists(Path.Combine(_data_directory, "restore-staging")));
    }

    [Fact]
    public async Task RestoreFromOtherPc_ImportsRecoveryKey()
    {
        var source_directory = Path.Combine(_data_directory, "origen");
        Directory.CreateDirectory(source_directory);
        var source_key = new MasterKeyManager(source_directory).GetOrCreateMasterKey();
        CreateDatabase(source_key, "De la otra PC", Path.Combine(source_directory, "inventory.db"));
        var backup = (await new BackupService(source_directory, utc_now: () => _now).CreateBackupAsync()).Backup;

        var target_key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(target_key, "Local");
        var service = CreateService();
        var rejected = await service.RequestRestoreAsync(backup.Path);
        var accepted = await service.RequestRestoreAsync(backup.Path, Convert.ToBase64String(source_key));

        var outcome = await service.RunPendingRestoreAsync();

        Assert.False(rejected.IsValid);
        Assert.True(accepted.IsValid, accepted.Message);
        Assert.Equal(RestoreStatus.Restored, outcome.Status);
        Assert.Equal(source_key, new MasterKeyManager(_data_directory).GetOrCreateMasterKey());
        Assert.Equal("De la otra PC", ReadName(source_key));
    }

    [Fact]
    public async Task RunPendingRestoreAsync_BackupDeletedMeanwhile_FailsWithoutTouchingData()
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(key, "Intacto");
        var service = CreateService();
        var backup = (await service.CreateBackupAsync()).Backup;
        await service.RequestRestoreAsync(backup.Path);
        File.Delete(backup.Path);

        var outcome = await service.RunPendingRestoreAsync();

        Assert.Equal(RestoreStatus.Failed, outcome.Status);
        Assert.Equal("Intacto", ReadName(key));
        Assert.False(service.IsRestorePending);
    }

    [Fact]
    public async Task RunPendingRestoreAsync_NoRequestOrUnreadable_ReportsIt()
    {
        var service = CreateService();
        Assert.Equal(RestoreStatus.NotRequested, (await service.RunPendingRestoreAsync()).Status);

        File.WriteAllBytes(Path.Combine(_data_directory, BackupService.restore_request_file_name), [1, 2, 3]);
        var outcome = await service.RunPendingRestoreAsync();

        Assert.Equal(RestoreStatus.Failed, outcome.Status);
        Assert.False(service.IsRestorePending);
    }

    [Fact]
    public async Task RunPendingRestoreAsync_DamagedCurrentDatabase_CopiesRawFilesAsSafety()
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        CreateDatabase(key, "Bueno");
        var service = CreateService();
        var backup = (await service.CreateBackupAsync()).Backup;
        await service.RequestRestoreAsync(backup.Path);
        File.WriteAllBytes(_database_path, new byte[4096]);

        var outcome = await service.RunPendingRestoreAsync();

        Assert.Equal(RestoreStatus.Restored, outcome.Status);
        Assert.True(Directory.Exists(outcome.SafetyCopyPath));
        Assert.Equal("Bueno", ReadName(key));
    }

    [Fact]
    public void LoadSettings_CorruptFile_ReturnsDefaults()
    {
        File.WriteAllText(Path.Combine(_data_directory, BackupService.settings_file_name), "{no es json");

        var settings = CreateService().LoadSettings();

        Assert.True(settings.IsAutomatic);
        Assert.Null(settings.DestinationDirectory);
    }

    [Fact]
    public void ComputeKeyFingerprint_IsStableAndDiffersByKey()
    {
        var first = BackupArchive.ComputeKeyFingerprint(new byte[32]);
        var second = BackupArchive.ComputeKeyFingerprint(Enumerable.Repeat((byte)1, 32).ToArray());

        Assert.Equal(first, BackupArchive.ComputeKeyFingerprint(new byte[32]));
        Assert.NotEqual(first, second);
        Assert.Equal(16, first.Length);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_data_directory))
        {
            Directory.Delete(_data_directory, recursive: true);
        }
    }

    private void CreateDatabase(byte[] key, string name, string? database_path = null)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = database_path ?? _database_path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Password = Convert.ToBase64String(key),
            Pooling = false
        }.ToString());
        connection.Open();
        Run(connection, "PRAGMA journal_mode = 'wal';");
        Run(connection, "CREATE TABLE items (name TEXT NOT NULL);");
        Run(connection, $"INSERT INTO items (name) VALUES ('{name}');");
    }

    private void Execute(byte[] key, string sql)
    {
        using var connection = MasterKeyRotation.OpenDatabase(_database_path, key);
        Run(connection, sql);
    }

    private string ReadName(byte[] key)
    {
        using var connection = MasterKeyRotation.OpenDatabase(_database_path, key);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM items;";
        return (string)command.ExecuteScalar()!;
    }

    private void WritePhoto(string name, byte[] content, byte[] key)
    {
        var photos_directory = Path.Combine(_data_directory, "photos");
        Directory.CreateDirectory(photos_directory);
        File.WriteAllBytes(Path.Combine(photos_directory, $"{name}.enc"), PhotoCipher.Encrypt(content, key));
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
