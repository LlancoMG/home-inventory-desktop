using System.Data.Common;
using HomeInventory.Application.Common;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Infrastructure.Storage;

/// <summary>
/// Fotos del modo nube (T-15.03): se guardan cifradas con AES-GCM en la tabla
/// <c>photo_blobs</c> de PostgreSQL, porque la PC y el servidor no comparten
/// carpetas. La clave de datos de la nube nunca viaja a la base.
/// </summary>
public sealed class DatabasePhotoStorageService : IPhotoStorageService, IPhotoArchive
{
    public const string path_prefix = "db/";

    private readonly Func<DbConnection> _connection_factory;
    private readonly byte[] _key;

    public DatabasePhotoStorageService(Func<DbConnection> connection_factory, byte[] encryption_key)
    {
        ArgumentNullException.ThrowIfNull(connection_factory);
        ArgumentNullException.ThrowIfNull(encryption_key);
        if (encryption_key.Length != PhotoCipher.key_size_bytes)
        {
            throw new ArgumentException($"La clave de cifrado debe tener exactamente {PhotoCipher.key_size_bytes} bytes.", nameof(encryption_key));
        }

        _connection_factory = connection_factory;
        _key = (byte[])encryption_key.Clone();
    }

    public async Task<StoredPhotoResult> StorePhotoAsync(
        Stream imageStream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(imageStream);
        var processed = PhotoProcessor.Process(imageStream);
        return await ImportAsync(processed.FullBytes, processed.ThumbnailBytes, processed.ContentType, cancellationToken);
    }

    public async Task<StoredPhotoResult> ImportAsync(
        byte[] full_bytes,
        byte[] thumbnail_bytes,
        string content_type,
        CancellationToken cancellation_token = default)
    {
        var file_id = Guid.CreateVersion7().ToString("N");
        var storage_path = $"{path_prefix}{file_id}";
        var thumbnail_path = $"{path_prefix}{file_id}_thumb";

        await using var connection = _connection_factory();
        await connection.OpenAsync(cancellation_token);
        await using var transaction = await connection.BeginTransactionAsync(cancellation_token);
        await InsertAsync(connection, transaction, storage_path, PhotoCipher.Encrypt(full_bytes, _key), cancellation_token);
        await InsertAsync(connection, transaction, thumbnail_path, PhotoCipher.Encrypt(thumbnail_bytes, _key), cancellation_token);
        await transaction.CommitAsync(cancellation_token);

        return new StoredPhotoResult(storage_path, thumbnail_path, full_bytes.Length, content_type);
    }

    public async Task<byte[]?> ReadPhotoAsync(
        string storagePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storagePath) || !storagePath.StartsWith(path_prefix, StringComparison.Ordinal))
        {
            return null;
        }

        await using var connection = _connection_factory();
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT content FROM photo_blobs WHERE id = @id;";
        AddParameter(command, "@id", storagePath);
        var content = await command.ExecuteScalarAsync(cancellationToken);
        return content is byte[] encrypted ? PhotoCipher.Decrypt(encrypted, _key) : null;
    }

    public Task<byte[]?> ReadThumbnailAsync(
        string thumbnailPath,
        CancellationToken cancellationToken = default) =>
        ReadPhotoAsync(thumbnailPath, cancellationToken);

    public async Task DeletePhotoAsync(
        string storagePath,
        string thumbnailPath,
        CancellationToken cancellationToken = default)
    {
        await using var connection = _connection_factory();
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM photo_blobs WHERE id = @storage OR id = @thumbnail;";
        AddParameter(command, "@storage", storagePath ?? string.Empty);
        AddParameter(command, "@thumbnail", thumbnailPath ?? string.Empty);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertAsync(
        DbConnection connection,
        DbTransaction transaction,
        string id,
        byte[] content,
        CancellationToken cancellation_token)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO photo_blobs (id, content) VALUES (@id, @content);";
        AddParameter(command, "@id", id);
        AddParameter(command, "@content", content);
        await command.ExecuteNonQueryAsync(cancellation_token);
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}

/// <summary>
/// Importa fotos ya procesadas (JPEG reencodificado y miniatura) sin volver a
/// procesarlas. Lo usa la migración de datos entre local y nube.
/// </summary>
public interface IPhotoArchive
{
    Task<StoredPhotoResult> ImportAsync(
        byte[] full_bytes,
        byte[] thumbnail_bytes,
        string content_type,
        CancellationToken cancellation_token = default);
}
