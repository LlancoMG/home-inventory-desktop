using System.Runtime.Versioning;
using HomeInventory.Application.Common;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Infrastructure.Storage;

public sealed class EncryptedPhotoStorageService : IPhotoStorageService, IPhotoArchive
{
    private readonly string _baseDirectory;
    private readonly Func<byte[]> _keyProvider;

    [SupportedOSPlatform("windows")]
    public EncryptedPhotoStorageService(string baseDirectory, MasterKeyManager masterKeyManager)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        ArgumentNullException.ThrowIfNull(masterKeyManager);

        _baseDirectory = baseDirectory;
        _keyProvider = () => masterKeyManager.GetOrCreateMasterKey();
    }

    public EncryptedPhotoStorageService(string baseDirectory, byte[] encryptionKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        ArgumentNullException.ThrowIfNull(encryptionKey);

        if (encryptionKey.Length != PhotoCipher.key_size_bytes)
        {
            throw new ArgumentException($"La clave de cifrado debe tener exactamente {PhotoCipher.key_size_bytes} bytes.", nameof(encryptionKey));
        }

        _baseDirectory = baseDirectory;
        var keyCopy = (byte[])encryptionKey.Clone();
        _keyProvider = () => keyCopy;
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
        ArgumentNullException.ThrowIfNull(full_bytes);
        ArgumentNullException.ThrowIfNull(thumbnail_bytes);

        Directory.CreateDirectory(Path.Combine(_baseDirectory, "photos"));

        var fileId = Guid.CreateVersion7().ToString("N");
        var relativeStoragePath = $"photos/{fileId}.enc";
        var relativeThumbnailPath = $"photos/{fileId}_thumb.enc";

        var key = _keyProvider();
        var encryptedFull = PhotoCipher.Encrypt(full_bytes, key);
        var encryptedThumb = PhotoCipher.Encrypt(thumbnail_bytes, key);

        await PhotoCipher.WriteAtomicallyAsync(ResolveInsideBase(relativeStoragePath)!, encryptedFull, cancellation_token);
        await PhotoCipher.WriteAtomicallyAsync(ResolveInsideBase(relativeThumbnailPath)!, encryptedThumb, cancellation_token);

        return new StoredPhotoResult(
            relativeStoragePath,
            relativeThumbnailPath,
            full_bytes.Length,
            content_type);
    }

    public async Task<byte[]?> ReadPhotoAsync(
        string storagePath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveInsideBase(storagePath);
        if (fullPath is null || !File.Exists(fullPath))
        {
            return null;
        }

        var encryptedBytes = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        return PhotoCipher.Decrypt(encryptedBytes, _keyProvider());
    }

    public async Task<byte[]?> ReadThumbnailAsync(
        string thumbnailPath,
        CancellationToken cancellationToken = default)
    {
        return await ReadPhotoAsync(thumbnailPath, cancellationToken);
    }

    public Task DeletePhotoAsync(
        string storagePath,
        string thumbnailPath,
        CancellationToken cancellationToken = default)
    {
        DeleteFileIfExists(storagePath);
        DeleteFileIfExists(thumbnailPath);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Las rutas vienen de la base: se aceptan solo si quedan dentro de la
    /// carpeta de datos, para que un registro alterado no lea ni borre
    /// archivos ajenos (por ejemplo con «..»).
    /// </summary>
    private string? ResolveInsideBase(string? relativeOrFullPath)
    {
        if (string.IsNullOrWhiteSpace(relativeOrFullPath))
        {
            return null;
        }

        var baseFullPath = Path.GetFullPath(_baseDirectory);
        var candidate = Path.GetFullPath(Path.IsPathRooted(relativeOrFullPath)
            ? relativeOrFullPath
            : Path.Combine(baseFullPath, relativeOrFullPath));
        var basePrefix = Path.EndsInDirectorySeparator(baseFullPath)
            ? baseFullPath
            : baseFullPath + Path.DirectorySeparatorChar;

        return candidate.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase) ? candidate : null;
    }

    private void DeleteFileIfExists(string? relativeOrFullPath)
    {
        var fullPath = ResolveInsideBase(relativeOrFullPath);
        if (fullPath is null || !File.Exists(fullPath))
        {
            return;
        }

        try
        {
            File.Delete(fullPath);
        }
        catch (IOException)
        {
            // Otro proceso puede tener el archivo abierto (antivirus, vista
            // previa): el registro ya se borró y el archivo queda huérfano.
        }
    }
}
