using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Attachments;

public sealed record SetPrimaryPhotoCommand(Guid AttachmentId);

public sealed class SetPrimaryPhotoHandler
{
    private readonly IAppDbContext _dbContext;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public SetPrimaryPhotoHandler(
        IAppDbContext dbContext,
        ICurrentUser currentUser,
        IClock clock)
    {
        _dbContext = dbContext;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        SetPrimaryPhotoCommand command,
        CancellationToken cancellationToken = default)
    {
        var targetAttachment = await _dbContext.Attachments
            .FirstOrDefaultAsync(att => att.Id == command.AttachmentId && att.HouseholdId == _currentUser.HouseholdId, cancellationToken);

        if (targetAttachment is null)
        {
            return Result.Failure(AttachmentErrors.NotFound);
        }

        if (targetAttachment.IsPrimary)
        {
            return Result.Success();
        }

        var existingPrimaries = await _dbContext.Attachments
            .Where(att => att.HouseholdId == _currentUser.HouseholdId &&
                          att.OwnerType == targetAttachment.OwnerType &&
                          att.OwnerId == targetAttachment.OwnerId &&
                          att.Id != targetAttachment.Id &&
                          att.IsPrimary)
            .ToListAsync(cancellationToken);

        foreach (var primary in existingPrimaries)
        {
            primary.SetPrimary(false, _clock.UtcNow);
        }

        targetAttachment.SetPrimary(true, _clock.UtcNow);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
