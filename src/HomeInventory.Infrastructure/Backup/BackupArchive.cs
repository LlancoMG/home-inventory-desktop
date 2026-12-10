using System.Globalization;
using System.IO.Compression;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HomeInventory.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace HomeInventory.Infrastructure.Backup;

public sealed record BackupFileEntry(string Path, long Size, string Sha256);

public sealed record BackupManifest(
    int FormatVersion,
    DateTimeOffset CreatedAtUtc,
    string KeyFingerprint,
    int PhotoCount,
    IReadOnlyList<BackupFileEntry> Files);

public sealed record BackupInfo(
    string Path,
    DateTimeOffset CreatedAtUtc,
    long SizeBytes,
    int PhotoCount,
    string KeyFingerprint);

public sealed record BackupVerification(
    bool IsValid,
    bool IsSameKey,
    string Message,
    BackupManifest? Manifest = null);

/// <summary>
/// Formato del respaldo: un .zip con la base SQLCipher (copiada con la API de
/// respaldo de SQLite, sigue cifrada con la misma clave), las fotos cifradas,
/// el identificador del hogar y un manifiesto con el SHA-256 de cada archivo.
/// El zip no agrega cifrado propio: todo lo sensible ya va cifrado y solo se
/// abre con la clave de esta PC o con la clave de recuperación.
/// </summary>
[SupportedOSPlatform("windows")]
public static class BackupArchive
{
    public const int format_version = 1;
    public const string file_prefix = "inventario-respaldo-";
    public const string file_extension = ".zip";
    public const string manifest_entry = "manifest.json";
    public const string database_entry = "inventory.db";
    public const string household_entry = "household.id";
    public const string photos_prefix = "photos/";

    private static readonly byte[] fingerprint_label = Encoding.UTF8.GetBytes("home-inventory-backup-fingerprint-v1");

    private static readonly JsonSerializerOptions json_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true
    };

    /// <summary>
    /// Huella de la clave para saber, sin abrir la base, si un respaldo se hizo
    /// con la clave actual. Es un HMAC: no permite recuperar la clave.
    /// </summary>
    public static string ComputeKeyFingerprint(byte[] key) =>
        Convert.ToHexString(HMACSHA256.HashData(key, fingerprint_label), 0, 8);

    public static string BuildFileName(DateTimeOffset created_at_utc) =>
        file_prefix + created_at_utc.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + file_extension;

    public static async Task<BackupInfo> CreateAsync(
        string data_directory,
        string database_path,
        byte[] key,
        string destination_directory,
        DateTimeOffset created_at_utc,
        CancellationToken cancellation_token = default)
    {
        Directory.CreateDirectory(destination_directory);
        var final_path = Path.Combine(destination_directory, BuildFileName(created_at_utc));
        var partial_path = final_path + ".partial";
        var snapshot_path = Path.Combine(Path.GetTempPath(), $"home-inventory-snapshot-{Guid.NewGuid():N}.db");

        try
        {
            SnapshotDatabase(database_path, snapshot_path, key);

            var files = new List<BackupFileEntry>();
            var photo_count = 0;
            await using (var zip_stream = new FileStream(partial_path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(zip_stream, ZipArchiveMode.Create))
            {
                files.Add(await AddFileAsync(archive, snapshot_path, database_entry, cancellation_token));

                var household_path = Path.Combine(data_directory, household_entry);
                if (File.Exists(household_path))
                {
                    files.Add(await AddFileAsync(archive, household_path, household_entry, cancellation_token));
                }

                var photos_directory = Path.Combine(data_directory, "photos");
                if (Directory.Exists(photos_directory))
                {
                    foreach (var photo_path in Directory.EnumerateFiles(photos_directory, "*.enc").Order(StringComparer.Ordinal))
                    {
                        files.Add(await AddFileAsync(archive, photo_path, photos_prefix + Path.GetFileName(photo_path), cancellation_token));
                        photo_count++;
                    }
                }

                var manifest = new BackupManifest(format_version, created_at_utc, ComputeKeyFingerprint(key), photo_count, files);
                var manifest_entry_file = archive.CreateEntry(manifest_entry, CompressionLevel.Optimal);
                await using var manifest_stream = manifest_entry_file.Open();
                await JsonSerializer.SerializeAsync(manifest_stream, manifest, json_options, cancellation_token);
            }

            File.Move(partial_path, final_path, overwrite: true);
            return new BackupInfo(final_path, created_at_utc, new FileInfo(final_path).Length, photo_count, ComputeKeyFingerprint(key));
        }
        finally
        {
            DeleteIfExists(partial_path);
            DeleteDatabaseFiles(snapshot_path);
        }
    }

    public static BackupManifest? ReadManifest(string backup_path)
    {
        try
        {
            using var archive = ZipFile.OpenRead(backup_path);
            var entry = archive.GetEntry(manifest_entry);
            if (entry is null)
            {
                return null;
            }

            using var stream = entry.Open();
            return JsonSerializer.Deserialize<BackupManifest>(stream, json_options);
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Comprueba el respaldo como si se fuera a restaurar: hashes de todos los
    /// archivos, y que la base abra con la clave y pase <c>integrity_check</c>.
    /// </summary>
    public static async Task<BackupVerification> VerifyAsync(
        string backup_path,
        byte[] key,
        CancellationToken cancellation_token = default)
    {
        if (!File.Exists(backup_path))
        {
            return new BackupVerification(false, false, "El archivo de respaldo no existe.");
        }

        var manifest = ReadManifest(backup_path);
        if (manifest is null || manifest.FormatVersion != format_version)
        {
            return new BackupVerification(false, false, "El archivo no es un respaldo válido de Inventario del Hogar.");
        }

        var is_same_key = string.Equals(manifest.KeyFingerprint, ComputeKeyFingerprint(key), StringComparison.Ordinal);
        if (!is_same_key)
        {
            return new BackupVerification(false, false, "El respaldo se hizo con otra clave: hace falta su clave de recuperación.", manifest);
        }

        var extract_directory = Path.Combine(Path.GetTempPath(), $"home-inventory-verify-{Guid.NewGuid():N}");
        try
        {
            var hash_error = await ExtractAndCheckAsync(backup_path, manifest, extract_directory, cancellation_token);
            if (hash_error is not null)
            {
                return new BackupVerification(false, true, hash_error, manifest);
            }

            var database_error = CheckDatabase(Path.Combine(extract_directory, database_entry), key);
            return database_error is null
                ? new BackupVerification(true, true, $"Respaldo correcto: base íntegra y {manifest.PhotoCount} archivos de fotos.", manifest)
                : new BackupVerification(false, true, database_error, manifest);
        }
        finally
        {
            DeleteDirectory(extract_directory);
        }
    }

    /// <summary>
    /// Extrae el respaldo en una carpeta y verifica cada archivo contra el
    /// manifiesto. Devuelve el error, o <c>null</c> si todo coincide.
    /// </summary>
    public static async Task<string?> ExtractAndCheckAsync(
        string backup_path,
        BackupManifest manifest,
        string destination_directory,
        CancellationToken cancellation_token = default)
    {
        Directory.CreateDirectory(destination_directory);
        var destination_root = Path.GetFullPath(destination_directory) + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(backup_path);
        foreach (var file in manifest.Files)
        {
            var target_path = Path.GetFullPath(Path.Combine(destination_directory, file.Path));
            if (!target_path.StartsWith(destination_root, StringComparison.OrdinalIgnoreCase))
            {
                return $"El respaldo contiene una ruta no permitida: {file.Path}.";
            }

            var entry = archive.GetEntry(file.Path);
            if (entry is null)
            {
                return $"Falta el archivo {file.Path} en el respaldo.";
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target_path)!);
            await using (var source = entry.Open())
            await using (var target = new FileStream(target_path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await source.CopyToAsync(target, cancellation_token);
            }

            if (!string.Equals(await HashFileAsync(target_path, cancellation_token), file.Sha256, StringComparison.Ordinal))
            {
                return $"El archivo {file.Path} está dañado (no coincide su SHA-256).";
            }
        }

        return null;
    }

    public static string? CheckDatabase(string database_path, byte[] key)
    {
        try
        {
            using var connection = MasterKeyRotation.OpenDatabase(database_path, key);
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check;";
            var result = command.ExecuteScalar() as string;
            return string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase)
                ? null
                : $"La base del respaldo no pasó la verificación de integridad ({result}).";
        }
        catch (SqliteException exception)
        {
            return $"La base del respaldo no se pudo abrir con la clave: {exception.Message}";
        }
    }

    public static void DeleteDatabaseFiles(string database_path)
    {
        DeleteIfExists(database_path);
        DeleteIfExists(database_path + "-wal");
        DeleteIfExists(database_path + "-shm");
    }

    public static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    // La API de respaldo de SQLite copia una foto coherente aunque la app
    // siga escribiendo; el destino se abre con la misma clave y queda cifrado.
    private static void SnapshotDatabase(string database_path, string snapshot_path, byte[] key)
    {
        using var source = MasterKeyRotation.OpenDatabase(database_path, key);
        using var destination = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = snapshot_path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Password = Convert.ToBase64String(key),
            Pooling = false
        }.ToString());
        destination.Open();
        source.BackupDatabase(destination);
    }

    private static async Task<BackupFileEntry> AddFileAsync(
        ZipArchive archive,
        string source_path,
        string entry_name,
        CancellationToken cancellation_token)
    {
        // Las fotos y la base ya están cifradas: comprimirlas no ahorra espacio.
        var entry = archive.CreateEntry(entry_name, CompressionLevel.NoCompression);
        await using (var source = new FileStream(source_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        await using (var target = entry.Open())
        {
            await source.CopyToAsync(target, cancellation_token);
        }

        return new BackupFileEntry(entry_name, new FileInfo(source_path).Length, await HashFileAsync(source_path, cancellation_token));
    }

    private static async Task<string> HashFileAsync(string path, CancellationToken cancellation_token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellation_token));
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
