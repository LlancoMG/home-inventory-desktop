using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Attachments;

public sealed record GetPhotoContentQuery(
    Guid AttachmentId,
    bool Thumbnail = false);

public sealed class GetPhotoContentHandler
{
    private readonly IAppDbContext _dbContext;
    private readonly IPhotoStorageService _photoStorageService;
    private readonly ICurrentUser _currentUser;

    public GetPhotoContentHandler(
        IAppDbContext dbContext,
        IPhotoStorageService photoStorageService,
        ICurrentUser currentUser)
    {
        _dbContext = dbContext;
        _photoStorageService = photoStorageService;
        _currentUser = currentUser;
    }

    public async Task<Result<PhotoContentDto>> HandleAsync(
        GetPhotoContentQuery query,
        CancellationToken cancellationToken = default)
    {
        var attachment = await _dbContext.Attachments
            .AsNoTracking()
            .FirstOrDefaultAsync(att => att.Id == query.AttachmentId && att.HouseholdId == _currentUser.HouseholdId, cancellationToken);

        if (attachment is null)
        {
            return Result<PhotoContentDto>.Failure(AttachmentErrors.NotFound);
        }

        byte[]? bytes;
        if (query.Thumbnail)
        {
            bytes = await _photoStorageService.ReadThumbnailAsync(attachment.ThumbnailPath, cancellationToken);
        }
        else
        {
            bytes = await _photoStorageService.ReadPhotoAsync(attachment.StoragePath, cancellationToken);
        }

        if (bytes is null || bytes.Length == 0)
        {
            return Result<PhotoContentDto>.Failure(AttachmentErrors.ContentReadFailed);
        }

        return Result<PhotoContentDto>.Success(new PhotoContentDto(bytes, attachment.ContentType));
    }
}
