using System.Security.Cryptography;
using HomeInventory.Infrastructure.Security;
using HomeInventory.Infrastructure.Storage;
using SkiaSharp;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class PhotoProcessorAndStorageTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    public PhotoProcessorAndStorageTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "HomeInventory_PhotoTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            try
            {
                Directory.Delete(_tempDirectory, true);
            }
            catch
            {
                // Limpieza best-effort
            }
        }
    }

    [Fact]
    public void PhotoProcessor_LargeImage_ScalesTo1600MaxAndGeneratesThumbnail()
    {
        using var testImageStream = CreateBitmapStream(2000, 1000, SKColors.CornflowerBlue);

        var result = PhotoProcessor.Process(testImageStream);

        Assert.NotNull(result);
        Assert.Equal(1600, result.FullWidth);
        Assert.Equal(800, result.FullHeight);
        Assert.Equal(256, result.ThumbnailWidth);
        Assert.Equal(128, result.ThumbnailHeight);
        Assert.Equal("image/jpeg", result.ContentType);
        Assert.True(result.FullBytes.Length > 0);
        Assert.True(result.ThumbnailBytes.Length > 0);

        // Validar que los bytes generados se decodifican como imágenes válidas
        using var decodedFull = SKBitmap.Decode(result.FullBytes);
        Assert.Equal(1600, decodedFull.Width);
        Assert.Equal(800, decodedFull.Height);

        using var decodedThumb = SKBitmap.Decode(result.ThumbnailBytes);
        Assert.Equal(256, decodedThumb.Width);
        Assert.Equal(128, decodedThumb.Height);
    }

    [Fact]
    public void PhotoProcessor_SmallImage_KeepsFullDimensionsAndGeneratesThumbnail()
    {
        using var testImageStream = CreateBitmapStream(100, 50, SKColors.Crimson);

        var result = PhotoProcessor.Process(testImageStream);

        Assert.Equal(100, result.FullWidth);
        Assert.Equal(50, result.FullHeight);
        Assert.Equal(100, result.ThumbnailWidth);
        Assert.Equal(50, result.ThumbnailHeight);
    }

    [Fact]
    public void PhotoProcessor_InvalidData_ThrowsArgumentException()
    {
        using var invalidStream = new MemoryStream([1, 2, 3, 4, 5]);

        Assert.Throws<ArgumentException>(() => PhotoProcessor.Process(invalidStream));
    }

    [Fact]
    public async Task EncryptedPhotoStorageService_StoresEncryptedFilesAndDecryptsSuccessfully()
    {
        var service = new EncryptedPhotoStorageService(_tempDirectory, _key);
        using var imageStream = CreateBitmapStream(1200, 800, SKColors.ForestGreen);

        var stored = await service.StorePhotoAsync(imageStream, "photo.jpg", "image/jpeg");

        Assert.NotNull(stored);
        Assert.StartsWith("photos/", stored.StoragePath);
        Assert.StartsWith("photos/", stored.ThumbnailPath);
        Assert.True(stored.SizeBytes > 0);

        var fullDiskPath = Path.Combine(_tempDirectory, stored.StoragePath);
        var thumbDiskPath = Path.Combine(_tempDirectory, stored.ThumbnailPath);
        Assert.True(File.Exists(fullDiskPath));
        Assert.True(File.Exists(thumbDiskPath));

        // Verificar que los bytes en disco están cifrados y NO contienen la cabecera JFIF en claro
        var encryptedBytes = await File.ReadAllBytesAsync(fullDiskPath);
        Assert.NotEqual((byte)0xFF, encryptedBytes[0]); // JFIF normalmente comienza con 0xFF, 0xD8

        // Descifrar y verificar
        var decryptedFull = await service.ReadPhotoAsync(stored.StoragePath);
        Assert.NotNull(decryptedFull);
        using var decodedImage = SKBitmap.Decode(decryptedFull);
        Assert.NotNull(decodedImage);
        Assert.Equal(1200, decodedImage.Width);
        Assert.Equal(800, decodedImage.Height);

        var decryptedThumb = await service.ReadThumbnailAsync(stored.ThumbnailPath);
        Assert.NotNull(decryptedThumb);
        using var decodedThumb = SKBitmap.Decode(decryptedThumb);
        Assert.NotNull(decodedThumb);
        Assert.Equal(256, decodedThumb.Width);

        // Borrado
        await service.DeletePhotoAsync(stored.StoragePath, stored.ThumbnailPath);
        Assert.False(File.Exists(fullDiskPath));
        Assert.False(File.Exists(thumbDiskPath));
    }

    [Fact]
    public async Task EncryptedPhotoStorageService_WrongKey_ThrowsCryptographicException()
    {
        var service = new EncryptedPhotoStorageService(_tempDirectory, _key);
        using var imageStream = CreateBitmapStream(400, 300, SKColors.Gold);
        var stored = await service.StorePhotoAsync(imageStream, "gold.jpg", "image/jpeg");

        var wrongKey = RandomNumberGenerator.GetBytes(32);
        var wrongService = new EncryptedPhotoStorageService(_tempDirectory, wrongKey);

        await Assert.ThrowsAnyAsync<CryptographicException>(() =>
            wrongService.ReadPhotoAsync(stored.StoragePath));
    }

    [Fact]
    public async Task EncryptedPhotoStorageService_NonExistentFile_ReturnsNull()
    {
        var service = new EncryptedPhotoStorageService(_tempDirectory, _key);

        var result = await service.ReadPhotoAsync("photos/does_not_exist.enc");

        Assert.Null(result);
    }

    [Fact]
    public async Task EncryptedPhotoStorageService_PathOutsideDataDirectory_IsIgnored()
    {
        var outside_path = Path.Combine(Path.GetTempPath(), $"fuera-{Guid.NewGuid():N}.enc");
        await File.WriteAllBytesAsync(outside_path, PhotoCipher.Encrypt([1, 2, 3], _key));
        try
        {
            var service = new EncryptedPhotoStorageService(_tempDirectory, _key);

            var read_relative = await service.ReadPhotoAsync($"../{Path.GetFileName(outside_path)}");
            var read_rooted = await service.ReadPhotoAsync(outside_path);
            await service.DeletePhotoAsync(outside_path, "../otro.enc");

            Assert.Null(read_relative);
            Assert.Null(read_rooted);
            Assert.True(File.Exists(outside_path));
        }
        finally
        {
            File.Delete(outside_path);
        }
    }

    [Fact]
    public async Task EncryptedPhotoStorageService_StorePhoto_LeavesNoTemporaryFiles()
    {
        var service = new EncryptedPhotoStorageService(_tempDirectory, _key);
        using var imageStream = CreateBitmapStream(200, 100, SKColors.Teal);

        await service.StorePhotoAsync(imageStream, "teal.jpg", "image/jpeg");

        Assert.Empty(Directory.GetFiles(Path.Combine(_tempDirectory, "photos"), "*.tmp"));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_tempDirectory, "photos"), "*.enc").Length);
    }

    [Fact]
    public void PhotoCipher_TruncatedPayloadOrWrongKeySize_Fails()
    {
        Assert.Throws<CryptographicException>(() => PhotoCipher.Decrypt([1, 2, 3], _key));
        Assert.False(PhotoCipher.TryDecrypt([1, 2, 3], _key, out var plaintext));
        Assert.Empty(plaintext);
        Assert.Throws<ArgumentException>(() => PhotoCipher.Encrypt([1], new byte[16]));
    }

    private static MemoryStream CreateBitmapStream(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(color);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);

        var memoryStream = new MemoryStream();
        data.SaveTo(memoryStream);
        memoryStream.Position = 0;
        return memoryStream;
    }
}
