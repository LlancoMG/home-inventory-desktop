using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace HomeInventory.Infrastructure.Security;

public enum KeyRotationStatus
{
    NotRequested,
    Rotated,
    RolledBack
}

public sealed record KeyRotationOutcome(
    KeyRotationStatus Status,
    int ReencryptedPhotoCount = 0,
    int UnreadablePhotoCount = 0,
    string? ErrorMessage = null);

/// <summary>
/// Rota la clave maestra: genera una clave nueva, vuelve a cifrar las fotos,
/// aplica <c>PRAGMA rekey</c> a la base SQLCipher y recién entonces guarda la
/// clave nueva con DPAPI. Se ejecuta al iniciar la app, antes de abrir la
/// base, para que ninguna conexión use la clave vieja a mitad del proceso.
/// Cada paso es idempotente: si el proceso se corta, el próximo inicio lo
/// retoma; si un paso falla, se vuelve a la clave anterior.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MasterKeyRotation
{
    public const string request_file_name = "key-rotation.request";
    public const string work_directory_name = "key-rotation";

    private const string prepared_marker_name = "prepared";
    private const string database_copy_name = "database.before-rotation";
    private const string old_key_directory_name = "old";
    private const string new_key_directory_name = "new";
    private const string photos_directory_name = "photos";

    private readonly string _data_directory;
    private readonly string _database_path;
    private readonly string _request_path;
    private readonly string _work_directory;
    private readonly MasterKeyManager _master_key_manager;

    public MasterKeyRotation(string data_directory, string database_file_name = "inventory.db")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(data_directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(database_file_name);

        _data_directory = data_directory;
        _database_path = Path.Combine(data_directory, database_file_name);
        _request_path = Path.Combine(data_directory, request_file_name);
        _work_directory = Path.Combine(data_directory, work_directory_name);
        _master_key_manager = new MasterKeyManager(data_directory);
    }

    public bool IsPending =>
        File.Exists(_request_path) || File.Exists(PreparedMarkerPath);

    private string PreparedMarkerPath => Path.Combine(_work_directory, prepared_marker_name);

    /// <summary>
    /// Deja pedida la rotación para el próximo inicio de la app.
    /// </summary>
    public void Request()
    {
        Directory.CreateDirectory(_data_directory);
        File.WriteAllText(
            _request_path,
            DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
    }

    public void CancelRequest()
    {
        if (File.Exists(_request_path))
        {
            File.Delete(_request_path);
        }
    }

    public async Task<KeyRotationOutcome> RunPendingAsync(CancellationToken cancellation_token = default)
    {
        if (!File.Exists(PreparedMarkerPath))
        {
            // Una preparación incompleta no tocó nada todavía: se descarta.
            DeleteWorkDirectory();
            if (!File.Exists(_request_path))
            {
                return new KeyRotationOutcome(KeyRotationStatus.NotRequested);
            }

            if (!_master_key_manager.HasMasterKey)
            {
                CancelRequest();
                return new KeyRotationOutcome(KeyRotationStatus.NotRequested);
            }

            Prepare();
        }

        var old_key = new MasterKeyManager(Path.Combine(_work_directory, old_key_directory_name)).GetOrCreateMasterKey();
        var new_key = new MasterKeyManager(Path.Combine(_work_directory, new_key_directory_name)).GetOrCreateMasterKey();
        try
        {
            var photo_result = await ReencryptPhotosAsync(old_key, new_key, cancellation_token);
            RekeyDatabase(old_key, new_key);
            _master_key_manager.SaveMasterKey(new_key);
            DeleteWorkDirectory();
            return new KeyRotationOutcome(
                KeyRotationStatus.Rotated,
                photo_result.Reencrypted,
                photo_result.Unreadable);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await RollBackAsync(old_key, new_key);
            return new KeyRotationOutcome(
                KeyRotationStatus.RolledBack,
                ErrorMessage: exception.Message);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(old_key);
            CryptographicOperations.ZeroMemory(new_key);
        }
    }

    /// <summary>
    /// Primer paso: guarda la clave actual, crea la nueva y copia la base.
    /// <see cref="RunPendingAsync"/> lo llama si hace falta; es público para
    /// poder probar la reanudación después de un corte.
    /// </summary>
    public void Prepare()
    {
        if (File.Exists(PreparedMarkerPath))
        {
            return;
        }

        Directory.CreateDirectory(_work_directory);

        var old_key_directory = Path.Combine(_work_directory, old_key_directory_name);
        Directory.CreateDirectory(old_key_directory);
        File.Copy(
            _master_key_manager.ProtectedKeyPath,
            Path.Combine(old_key_directory, Path.GetFileName(_master_key_manager.ProtectedKeyPath)),
            overwrite: true);

        var new_key = new MasterKeyManager(Path.Combine(_work_directory, new_key_directory_name)).GetOrCreateMasterKey();
        CryptographicOperations.ZeroMemory(new_key);

        // Copia previa de la base: si el rekey falla, se vuelve a ella.
        CopyDatabaseFiles(_database_path, Path.Combine(_work_directory, database_copy_name));

        File.WriteAllText(PreparedMarkerPath, DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        CancelRequest();
    }

    private async Task<(int Reencrypted, int Unreadable)> ReencryptPhotosAsync(
        byte[] from_key,
        byte[] to_key,
        CancellationToken cancellation_token)
    {
        var photos_directory = Path.Combine(_data_directory, photos_directory_name);
        if (!Directory.Exists(photos_directory))
        {
            return (0, 0);
        }

        var reencrypted = 0;
        var unreadable = 0;
        foreach (var photo_path in Directory.EnumerateFiles(photos_directory, "*.enc"))
        {
            cancellation_token.ThrowIfCancellationRequested();
            var payload = await File.ReadAllBytesAsync(photo_path, cancellation_token);
            if (PhotoCipher.TryDecrypt(payload, to_key, out _))
            {
                // Ya quedó con la clave de destino en un intento anterior.
                reencrypted++;
                continue;
            }

            if (!PhotoCipher.TryDecrypt(payload, from_key, out var plaintext))
            {
                // Un archivo dañado no debe bloquear la rotación para siempre.
                unreadable++;
                continue;
            }

            await PhotoCipher.WriteAtomicallyAsync(photo_path, PhotoCipher.Encrypt(plaintext, to_key), cancellation_token);
            CryptographicOperations.ZeroMemory(plaintext);
            reencrypted++;
        }

        return (reencrypted, unreadable);
    }

    private void RekeyDatabase(byte[] old_key, byte[] new_key)
    {
        if (!File.Exists(_database_path) || CanOpenDatabase(_database_path, new_key))
        {
            return;
        }

        using (var connection = OpenDatabase(_database_path, old_key))
        {
            ExecutePragma(connection, $"PRAGMA rekey = '{Convert.ToBase64String(new_key)}';");
        }

        if (!CanOpenDatabase(_database_path, new_key))
        {
            throw new CryptographicException("La base no se pudo abrir con la clave nueva después del cambio.");
        }
    }

    private async Task RollBackAsync(byte[] old_key, byte[] new_key)
    {
        await ReencryptPhotosAsync(new_key, old_key, CancellationToken.None);

        if (File.Exists(_database_path) && !CanOpenDatabase(_database_path, old_key))
        {
            if (CanOpenDatabase(_database_path, new_key))
            {
                using var connection = OpenDatabase(_database_path, new_key);
                ExecutePragma(connection, $"PRAGMA rekey = '{Convert.ToBase64String(old_key)}';");
            }
            else
            {
                RestoreDatabaseCopy();
            }
        }

        _master_key_manager.SaveMasterKey(old_key);
        DeleteWorkDirectory();
    }

    private void RestoreDatabaseCopy()
    {
        var copy_path = Path.Combine(_work_directory, database_copy_name);
        if (!File.Exists(copy_path))
        {
            return;
        }

        DeleteIfExists(_database_path + "-wal");
        DeleteIfExists(_database_path + "-shm");
        CopyDatabaseFiles(copy_path, _database_path);
    }

    public static bool CanOpenDatabase(string database_path, byte[] key)
    {
        try
        {
            using var connection = OpenDatabase(database_path, key);
            return true;
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    public static SqliteConnection OpenDatabase(string database_path, byte[] key)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = database_path,
            Mode = SqliteOpenMode.ReadWrite,
            Password = Convert.ToBase64String(key),
            Pooling = false
        }.ToString());

        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM sqlite_master;";
            command.ExecuteScalar();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void ExecutePragma(SqliteConnection connection, string pragma)
    {
        using var command = connection.CreateCommand();
        command.CommandText = pragma;
        command.ExecuteNonQuery();
    }

    private static void CopyDatabaseFiles(string source_path, string destination_path)
    {
        if (!File.Exists(source_path))
        {
            return;
        }

        File.Copy(source_path, destination_path, overwrite: true);
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            if (File.Exists(source_path + suffix))
            {
                File.Copy(source_path + suffix, destination_path + suffix, overwrite: true);
            }
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private void DeleteWorkDirectory()
    {
        if (Directory.Exists(_work_directory))
        {
            Directory.Delete(_work_directory, recursive: true);
        }
    }
}
