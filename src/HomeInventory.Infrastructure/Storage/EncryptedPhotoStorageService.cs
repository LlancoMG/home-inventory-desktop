using System.Runtime.Versioning;
using System.Security.Cryptography;
using HomeInventory.Application.Common;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Infrastructure.Storage;

public sealed class EncryptedPhotoStorageService : IPhotoStorageService
{
    private const int NonceSizeBytes = 12;
    private const int TagSizeBytes = 16;
    private const int KeySizeBytes = 32;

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

        if (encryptionKey.Length != KeySizeBytes)
        {
            throw new ArgumentException($"La clave de cifrado debe tener exactamente {KeySizeBytes} bytes.", nameof(encryptionKey));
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

        var photosDirectory = Path.Combine(_baseDirectory, "photos");
        Directory.CreateDirectory(photosDirectory);

        var fileId = Guid.CreateVersion7().ToString("N");
        var relativeStoragePath = Path.Combine("photos", $"{fileId}.enc").Replace('\\', '/');
        var relativeThumbnailPath = Path.Combine("photos", $"{fileId}_thumb.enc").Replace('\\', '/');

        var fullStoragePath = Path.Combine(_baseDirectory, relativeStoragePath);
        var fullThumbnailPath = Path.Combine(_baseDirectory, relativeThumbnailPath);

        var key = _keyProvider();
        try
        {
            var encryptedFull = Encrypt(processed.FullBytes, key);
            var encryptedThumb = Encrypt(processed.ThumbnailBytes, key);

            await File.WriteAllBytesAsync(fullStoragePath, encryptedFull, cancellationToken);
            await File.WriteAllBytesAsync(fullThumbnailPath, encryptedThumb, cancellationToken);

            return new StoredPhotoResult(
                relativeStoragePath,
                relativeThumbnailPath,
                processed.FullBytes.Length,
                processed.ContentType);
        }
        finally
        {
            // Limpiar clave si no es la copia cacheada
        }
    }

    public async Task<byte[]?> ReadPhotoAsync(
        string storagePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storagePath))
        {
            return null;
        }

        var fullPath = Path.IsPathRooted(storagePath)
            ? storagePath
            : Path.Combine(_baseDirectory, storagePath);

        if (!File.Exists(fullPath))
        {
            return null;
        }

        var encryptedBytes = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        var key = _keyProvider();
        return Decrypt(encryptedBytes, key);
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

    private void DeleteFileIfExists(string? relativeOrFullPath)
    {
        if (string.IsNullOrWhiteSpace(relativeOrFullPath))
        {
            return;
        }

        var fullPath = Path.IsPathRooted(relativeOrFullPath)
            ? relativeOrFullPath
            : Path.Combine(_baseDirectory, relativeOrFullPath);

        if (File.Exists(fullPath))
        {
            try
            {
                File.Delete(fullPath);
            }
            catch (IOException)
            {
                // Silenciar errores de concurrencia al borrar archivo
            }
        }
    }

    private static byte[] Encrypt(byte[] plaintext, byte[] key)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        var tag = new byte[TagSizeBytes];
        var ciphertext = new byte[plaintext.Length];

        using (var aesGcm = new AesGcm(key, TagSizeBytes))
        {
            aesGcm.Encrypt(nonce, plaintext, ciphertext, tag);
        }

        var result = new byte[NonceSizeBytes + TagSizeBytes + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, result, 0, NonceSizeBytes);
        Buffer.BlockCopy(tag, 0, result, NonceSizeBytes, TagSizeBytes);
        Buffer.BlockCopy(ciphertext, 0, result, NonceSizeBytes + TagSizeBytes, ciphertext.Length);
        return result;
    }

    private static byte[] Decrypt(byte[] encryptedPayload, byte[] key)
    {
        if (encryptedPayload.Length < NonceSizeBytes + TagSizeBytes)
        {
            throw new CryptographicException("El archivo cifrado está corrupto o truncado.");
        }

        var nonce = new byte[NonceSizeBytes];
        var tag = new byte[TagSizeBytes];
        var ciphertextSize = encryptedPayload.Length - NonceSizeBytes - TagSizeBytes;
        var ciphertext = new byte[ciphertextSize];
        var plaintext = new byte[ciphertextSize];

        Buffer.BlockCopy(encryptedPayload, 0, nonce, 0, NonceSizeBytes);
        Buffer.BlockCopy(encryptedPayload, NonceSizeBytes, tag, 0, TagSizeBytes);
        Buffer.BlockCopy(encryptedPayload, NonceSizeBytes + TagSizeBytes, ciphertext, 0, ciphertextSize);

        using (var aesGcm = new AesGcm(key, TagSizeBytes))
        {
            aesGcm.Decrypt(nonce, ciphertext, tag, plaintext);
        }

        return plaintext;
    }
}
