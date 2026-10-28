using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Attachments;

public sealed record DeletePhotoCommand(Guid AttachmentId);

public sealed class DeletePhotoHandler
{
    private readonly IAppDbContext _dbContext;
    private readonly IPhotoStorageService _photoStorageService;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DeletePhotoHandler(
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

    public async Task<Result> HandleAsync(
        DeletePhotoCommand command,
        CancellationToken cancellationToken = default)
    {
        var attachment = await _dbContext.Attachments
            .FirstOrDefaultAsync(att => att.Id == command.AttachmentId && att.HouseholdId == _currentUser.HouseholdId, cancellationToken);

        if (attachment is null)
        {
            return Result.Failure(AttachmentErrors.NotFound);
        }

        var wasPrimary = attachment.IsPrimary;
        var ownerType = attachment.OwnerType;
        var ownerId = attachment.OwnerId;

        // Marcado de borrado lógico
        attachment.Delete(_clock.UtcNow);

        // Si era la foto primaria, intentamos promover otra foto activa
        if (wasPrimary)
        {
            var candidates = await _dbContext.Attachments
                .Where(att => att.HouseholdId == _currentUser.HouseholdId &&
                              att.OwnerType == ownerType &&
                              att.OwnerId == ownerId &&
                              att.Id != attachment.Id &&
                              att.DeletedAtUtc == null)
                .ToListAsync(cancellationToken);

            var nextPhoto = candidates
                .OrderByDescending(att => att.CreatedAtUtc)
                .FirstOrDefault();

            if (nextPhoto is not null)
            {
                nextPhoto.SetPrimary(true, _clock.UtcNow);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        // Borrado del almacenamiento cifrado en disco
        await _photoStorageService.DeletePhotoAsync(attachment.StoragePath, attachment.ThumbnailPath, cancellationToken);

        return Result.Success();
    }
}
