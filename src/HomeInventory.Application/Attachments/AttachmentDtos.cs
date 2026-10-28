using HomeInventory.Domain.Attachments;

namespace HomeInventory.Application.Attachments;

public sealed record AttachmentDto(
    Guid Id,
    AttachmentOwnerType OwnerType,
    Guid OwnerId,
    string StoragePath,
    string ThumbnailPath,
    string ContentType,
    long SizeBytes,
    bool IsPrimary,
    DateTimeOffset CreatedAtUtc);

public sealed record PhotoContentDto(
    byte[] Bytes,
    string ContentType);
