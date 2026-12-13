using HomeInventory.Application.Common;
using HomeInventory.Domain.Attachments;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Attachments;

public sealed record AttachPhotoCommand(
    Guid OwnerId,
    AttachmentOwnerType OwnerType,
    Stream ImageStream,
    string FileName,
    string ContentType,
    bool IsPrimary = false);

public sealed class AttachPhotoHandler
{
    private static readonly string[] AllowedContentTypes = ["image/jpeg", "image/jpg", "image/png", "image/webp"];
    private const long MaxFileSizeBytes = 20 * 1024 * 1024;

    private readonly IAppDbContext _dbContext;
    private readonly IPhotoStorageService _photoStorageService;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public AttachPhotoHandler(
        IAppDbContext dbContext,
        IPhotoStorageService photoStorageService,
        ICurrentUser currentUser,
        IClock clock)
    {
        _dbContext = dbContext;
        _photoStorageService = photoStorageService;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<Result<AttachmentDto>> HandleAsync(
        AttachPhotoCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.OwnerId == Guid.Empty)
        {
            return Result<AttachmentDto>.Failure(
                new Error("Attachment.OwnerIdRequired", "El identificador del propietario es obligatorio.", ErrorType.Validation));
        }

        if (command.ImageStream is null)
        {
            return Result<AttachmentDto>.Failure(AttachmentErrors.EmptyContent);
        }

        if (command.ImageStream.CanSeek && command.ImageStream.Length == 0)
        {
            return Result<AttachmentDto>.Failure(AttachmentErrors.EmptyContent);
        }

        if (command.ImageStream.CanSeek && command.ImageStream.Length > MaxFileSizeBytes)
        {
            return Result<AttachmentDto>.Failure(AttachmentErrors.FileTooLarge);
        }

        if (string.IsNullOrWhiteSpace(command.ContentType) ||
            !AllowedContentTypes.Contains(command.ContentType.Trim().ToLowerInvariant()))
        {
            return Result<AttachmentDto>.Failure(AttachmentErrors.InvalidContentType);
        }

        if (command.OwnerType == AttachmentOwnerType.Item)
        {
            var itemExists = await _dbContext.Items
                .AnyAsync(item => item.Id == command.OwnerId && item.HouseholdId == _currentUser.HouseholdId, cancellationToken);
            if (!itemExists)
            {
                return Result<AttachmentDto>.Failure(AttachmentErrors.OwnerNotFound);
            }
        }
        else if (command.OwnerType == AttachmentOwnerType.Space)
        {
            var spaceExists = await _dbContext.Spaces
                .AnyAsync(space => space.Id == command.OwnerId && space.HouseholdId == _currentUser.HouseholdId, cancellationToken);
            if (!spaceExists)
            {
                return Result<AttachmentDto>.Failure(AttachmentErrors.OwnerNotFound);
            }
        }

        var shouldBePrimary = command.IsPrimary;

        if (shouldBePrimary)
        {
            var existingPrimaries = await _dbContext.Attachments
                .Where(attachment => attachment.HouseholdId == _currentUser.HouseholdId &&
                                     attachment.OwnerType == command.OwnerType &&
                                     attachment.OwnerId == command.OwnerId &&
                                     attachment.IsPrimary)
                .ToListAsync(cancellationToken);

            foreach (var primary in existingPrimaries)
            {
                primary.SetPrimary(false, _clock.UtcNow);
            }
        }
        else
        {
            var hasAnyPhotos = await _dbContext.Attachments
                .AnyAsync(attachment => attachment.HouseholdId == _currentUser.HouseholdId &&
                                        attachment.OwnerType == command.OwnerType &&
                                        attachment.OwnerId == command.OwnerId, cancellationToken);
            if (!hasAnyPhotos)
            {
                shouldBePrimary = true;
            }
        }

        var stored = await _photoStorageService.StorePhotoAsync(
            command.ImageStream,
            command.FileName,
            command.ContentType,
            cancellationToken);

        var attachment = Attachment.Create(
            _currentUser.HouseholdId,
            command.OwnerType,
            command.OwnerId,
            stored.StoragePath,
            stored.ThumbnailPath,
            stored.ContentType,
            stored.SizeBytes,
            shouldBePrimary);

        _dbContext.Attachments.Add(attachment);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<AttachmentDto>.Success(new AttachmentDto(
            attachment.Id,
            attachment.OwnerType,
            attachment.OwnerId,
            attachment.StoragePath,
            attachment.ThumbnailPath,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.IsPrimary,
            attachment.CreatedAtUtc));
    }
}
