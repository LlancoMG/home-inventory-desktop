namespace HomeInventory.Application.Common;

public sealed record StoredPhotoResult(
    string StoragePath,
    string ThumbnailPath,
    long SizeBytes,
    string ContentType);

public interface IPhotoStorageService
{
    Task<StoredPhotoResult> StorePhotoAsync(
        Stream imageStream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default);

    Task<byte[]?> ReadPhotoAsync(
        string storagePath,
        CancellationToken cancellationToken = default);

    Task<byte[]?> ReadThumbnailAsync(
        string thumbnailPath,
        CancellationToken cancellationToken = default);

    Task DeletePhotoAsync(
        string storagePath,
        string thumbnailPath,
        CancellationToken cancellationToken = default);
}
