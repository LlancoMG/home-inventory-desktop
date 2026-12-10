using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Infrastructure.Backup;

public sealed record BackupSettings(
    string? DestinationDirectory = null,
    bool IsAutomatic = true,
    DateTimeOffset? LastBackupAtUtc = null,
    string? LastError = null);

public sealed record BackupResult(
    BackupInfo Backup,
    BackupVerification Verification,
    int DeletedOldBackups);

public enum RestoreStatus
{
    NotRequested,
    Restored,
    Failed
}

public sealed record RestoreOutcome(
    RestoreStatus Status,
    string? BackupFileName = null,
    string? SafetyCopyPath = null,
    string? ErrorMessage = null);

/// <summary>
/// Respaldos automáticos y manuales de la carpeta de datos, con retención y
/// verificación, y restauración diferida al próximo inicio (antes de abrir la
/// base). La configuración vive junto a la base, por PC.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class BackupService
{
    public const int keep_count = 7;
    public const string settings_file_name = "backup.settings.json";
    public const string restore_request_file_name = "backup-restore.request";
    public const string default_destination_name = "backups";
    public const string safety_directory_name = "restore-safety";

    private const string staging_directory_name = "restore-staging";
    private const string previous_photos_directory_name = "photos.previous";

    public static readonly TimeSpan automatic_interval = TimeSpan.FromDays(1);

    private static readonly byte[] restore_request_entropy = Encoding.UTF8.GetBytes("home-inventory-restore-request-v1");

    private static readonly JsonSerializerOptions json_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true
    };

    private readonly string _data_directory;
    private readonly string _database_path;
    private readonly Func<DateTimeOffset> _utc_now;

    public BackupService(
        string data_directory,
        string database_file_name = "inventory.db",
        Func<DateTimeOffset>? utc_now = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(data_directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(database_file_name);

        _data_directory = data_directory;
        _database_path = Path.Combine(data_directory, database_file_name);
        _utc_now = utc_now ?? (() => DateTimeOffset.UtcNow);
    }

    public string DefaultDestinationDirectory => Path.Combine(_data_directory, default_destination_name);

    public string DestinationDirectory =>
        LoadSettings().DestinationDirectory is { Length: > 0 } destination ? destination : DefaultDestinationDirectory;

    public bool IsRestorePending => File.Exists(RestoreRequestPath);

    private string SettingsPath => Path.Combine(_data_directory, settings_file_name);

    private string RestoreRequestPath => Path.Combine(_data_directory, restore_request_file_name);

    public BackupSettings LoadSettings()
    {
        if (!File.Exists(SettingsPath))
        {
            return new BackupSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<BackupSettings>(File.ReadAllText(SettingsPath), json_options) ?? new BackupSettings();
        }
        catch (JsonException)
        {
            return new BackupSettings();
        }
    }

    public void SaveSettings(string? destination_directory, bool is_automatic)
    {
        var destination = string.IsNullOrWhiteSpace(destination_directory)
            ? null
            : Path.GetFullPath(destination_directory);
        WriteSettings(LoadSettings() with { DestinationDirectory = destination, IsAutomatic = is_automatic });
    }

    public IReadOnlyList<BackupInfo> ListBackups()
    {
        var destination = DestinationDirectory;
        if (!Directory.Exists(destination))
        {
            return [];
        }

        return Directory
            .EnumerateFiles(destination, BackupArchive.file_prefix + "*" + BackupArchive.file_extension)
            .Select(path => (Path: path, Manifest: BackupArchive.ReadManifest(path)))
            .Where(candidate => candidate.Manifest is not null)
            .Select(candidate => new BackupInfo(
                candidate.Path,
                candidate.Manifest!.CreatedAtUtc,
                new FileInfo(candidate.Path).Length,
                candidate.Manifest.PhotoCount,
                candidate.Manifest.KeyFingerprint))
            .OrderByDescending(backup => backup.CreatedAtUtc)
            .ToList();
    }

    /// <summary>
    /// Fuerza el próximo respaldo automático. Se usa tras cambiar la clave:
    /// los respaldos anteriores solo se abren con la clave vieja.
    /// </summary>
    public void MarkBackupDue() =>
        WriteSettings(LoadSettings() with { LastBackupAtUtc = null });

    public bool IsAutomaticBackupDue()
    {
        var settings = LoadSettings();
        return settings.IsAutomatic
            && (settings.LastBackupAtUtc is not { } last_backup || _utc_now() - last_backup >= automatic_interval);
    }

    /// <summary>
    /// Crea un respaldo, lo verifica como si se fuera a restaurar y borra los
    /// respaldos más viejos de la carpeta por encima de <see cref="keep_count"/>.
    /// </summary>
    public async Task<BackupResult> CreateBackupAsync(CancellationToken cancellation_token = default)
    {
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        try
        {
            var backup = await BackupArchive.CreateAsync(
                _data_directory,
                _database_path,
                key,
                DestinationDirectory,
                _utc_now(),
                cancellation_token);
            var verification = await BackupArchive.VerifyAsync(backup.Path, key, cancellation_token);
            var deleted = verification.IsValid ? PruneOldBackups() : 0;
            WriteSettings(LoadSettings() with
            {
                LastBackupAtUtc = verification.IsValid ? backup.CreatedAtUtc : LoadSettings().LastBackupAtUtc,
                LastError = verification.IsValid ? null : verification.Message
            });
            return new BackupResult(backup, verification, deleted);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            WriteSettings(LoadSettings() with { LastError = exception.Message });
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public async Task<BackupResult?> RunAutomaticIfDueAsync(CancellationToken cancellation_token = default)
    {
        if (!IsAutomaticBackupDue() || !File.Exists(_database_path))
        {
            return null;
        }

        return await CreateBackupAsync(cancellation_token);
    }

    /// <summary>
    /// Verifica un respaldo con la clave actual o, si se hizo en otra PC o
    /// antes de cambiar la clave, con su clave de recuperación.
    /// </summary>
    public async Task<BackupVerification> VerifyAsync(
        string backup_path,
        string? recovery_key = null,
        CancellationToken cancellation_token = default)
    {
        if (!TryResolveKey(recovery_key, out var key, out var error))
        {
            return new BackupVerification(false, false, error!);
        }

        try
        {
            return await BackupArchive.VerifyAsync(backup_path, key, cancellation_token);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Deja pedida la restauración para el próximo inicio. El pedido se guarda
    /// con DPAPI porque puede llevar la clave de recuperación del respaldo.
    /// </summary>
    public async Task<BackupVerification> RequestRestoreAsync(
        string backup_path,
        string? recovery_key = null,
        CancellationToken cancellation_token = default)
    {
        var verification = await VerifyAsync(backup_path, recovery_key, cancellation_token);
        if (!verification.IsValid)
        {
            return verification;
        }

        var request = JsonSerializer.SerializeToUtf8Bytes(
            new RestoreRequest(Path.GetFullPath(backup_path), string.IsNullOrWhiteSpace(recovery_key) ? null : recovery_key.Trim()),
            json_options);
        var protected_request = ProtectedData.Protect(request, restore_request_entropy, DataProtectionScope.CurrentUser);
        CryptographicOperations.ZeroMemory(request);
        File.WriteAllBytes(RestoreRequestPath, protected_request);
        return verification;
    }

    public void CancelRestore()
    {
        if (File.Exists(RestoreRequestPath))
        {
            File.Delete(RestoreRequestPath);
        }
    }

    /// <summary>
    /// Aplica la restauración pedida. Antes guarda una copia de los datos
    /// actuales en <c>restore-safety</c>; si el respaldo no pasa la
    /// verificación, no se toca nada.
    /// </summary>
    public async Task<RestoreOutcome> RunPendingRestoreAsync(CancellationToken cancellation_token = default)
    {
        if (!IsRestorePending)
        {
            return new RestoreOutcome(RestoreStatus.NotRequested);
        }

        var request = ReadRestoreRequest();
        if (request is null)
        {
            CancelRestore();
            return new RestoreOutcome(RestoreStatus.Failed, ErrorMessage: "El pedido de restauración no se pudo leer.");
        }

        var backup_file_name = Path.GetFileName(request.BackupPath);
        var verification = await VerifyAsync(request.BackupPath, request.RecoveryKey, cancellation_token);
        if (!verification.IsValid)
        {
            CancelRestore();
            return new RestoreOutcome(RestoreStatus.Failed, backup_file_name, ErrorMessage: verification.Message);
        }

        var safety_path = await CreateSafetyCopyAsync(cancellation_token);
        var staging_directory = Path.Combine(_data_directory, staging_directory_name);
        BackupArchive.DeleteDirectory(staging_directory);
        try
        {
            var extract_error = await BackupArchive.ExtractAndCheckAsync(
                request.BackupPath, verification.Manifest!, staging_directory, cancellation_token);
            if (extract_error is not null)
            {
                CancelRestore();
                return new RestoreOutcome(RestoreStatus.Failed, backup_file_name, safety_path, extract_error);
            }

            ReplaceDataFiles(staging_directory);
            if (request.RecoveryKey is { Length: > 0 } recovery_key)
            {
                new MasterKeyManager(_data_directory).ImportRecoveryKey(recovery_key);
            }

            CancelRestore();
            return new RestoreOutcome(RestoreStatus.Restored, backup_file_name, safety_path);
        }
        finally
        {
            BackupArchive.DeleteDirectory(staging_directory);
        }
    }

    private RestoreRequest? ReadRestoreRequest()
    {
        try
        {
            var request = ProtectedData.Unprotect(File.ReadAllBytes(RestoreRequestPath), restore_request_entropy, DataProtectionScope.CurrentUser);
            try
            {
                return JsonSerializer.Deserialize<RestoreRequest>(request, json_options);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(request);
            }
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }

    private async Task<string?> CreateSafetyCopyAsync(CancellationToken cancellation_token)
    {
        if (!File.Exists(_database_path))
        {
            return null;
        }

        var safety_directory = Path.Combine(_data_directory, safety_directory_name);
        var key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
        try
        {
            var backup = await BackupArchive.CreateAsync(
                _data_directory, _database_path, key, safety_directory, _utc_now(), cancellation_token);
            return backup.Path;
        }
        catch (Exception exception) when (exception is Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            // La base actual puede estar dañada (por eso se restaura): se copian
            // los archivos tal como están.
            var raw_directory = Path.Combine(safety_directory, $"archivos-{_utc_now():yyyyMMdd-HHmmss}");
            Directory.CreateDirectory(raw_directory);
            File.Copy(_database_path, Path.Combine(raw_directory, Path.GetFileName(_database_path)), overwrite: true);
            CopyDirectory(Path.Combine(_data_directory, "photos"), Path.Combine(raw_directory, "photos"));
            return raw_directory;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private void ReplaceDataFiles(string staging_directory)
    {
        BackupArchive.DeleteDatabaseFiles(_database_path);
        File.Move(Path.Combine(staging_directory, BackupArchive.database_entry), _database_path);

        var staged_household = Path.Combine(staging_directory, BackupArchive.household_entry);
        if (File.Exists(staged_household))
        {
            File.Move(staged_household, Path.Combine(_data_directory, BackupArchive.household_entry), overwrite: true);
        }

        var photos_directory = Path.Combine(_data_directory, "photos");
        var previous_photos_directory = Path.Combine(_data_directory, previous_photos_directory_name);
        BackupArchive.DeleteDirectory(previous_photos_directory);
        if (Directory.Exists(photos_directory))
        {
            Directory.Move(photos_directory, previous_photos_directory);
        }

        var staged_photos = Path.Combine(staging_directory, "photos");
        if (Directory.Exists(staged_photos))
        {
            Directory.Move(staged_photos, photos_directory);
        }

        BackupArchive.DeleteDirectory(previous_photos_directory);
    }

    private int PruneOldBackups()
    {
        var old_backups = ListBackups().Skip(keep_count).ToList();
        foreach (var backup in old_backups)
        {
            File.Delete(backup.Path);
        }

        return old_backups.Count;
    }

    private bool TryResolveKey(string? recovery_key, out byte[] key, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(recovery_key))
        {
            key = new MasterKeyManager(_data_directory).GetOrCreateMasterKey();
            return true;
        }

        try
        {
            key = Convert.FromBase64String(recovery_key.Trim());
        }
        catch (FormatException)
        {
            key = [];
            error = "La clave de recuperación no tiene un formato válido.";
            return false;
        }

        if (key.Length == PhotoCipher.key_size_bytes)
        {
            return true;
        }

        error = "La clave de recuperación no tiene el tamaño esperado.";
        return false;
    }

    private void WriteSettings(BackupSettings settings)
    {
        Directory.CreateDirectory(_data_directory);
        var temporary_path = SettingsPath + ".tmp";
        File.WriteAllText(temporary_path, JsonSerializer.Serialize(settings, json_options));
        File.Move(temporary_path, SettingsPath, overwrite: true);
    }

    private static void CopyDirectory(string source_directory, string destination_directory)
    {
        if (!Directory.Exists(source_directory))
        {
            return;
        }

        Directory.CreateDirectory(destination_directory);
        foreach (var file in Directory.EnumerateFiles(source_directory))
        {
            File.Copy(file, Path.Combine(destination_directory, Path.GetFileName(file)), overwrite: true);
        }
    }

    private sealed record RestoreRequest(string BackupPath, string? RecoveryKey);
}
