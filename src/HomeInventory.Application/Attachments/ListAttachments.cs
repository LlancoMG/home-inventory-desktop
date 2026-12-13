using HomeInventory.Application.Common;
using HomeInventory.Domain.Attachments;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Attachments;

public sealed record ListAttachmentsQuery(
    Guid OwnerId,
    AttachmentOwnerType OwnerType);

public sealed class ListAttachmentsHandler
{
    private readonly IAppDbContext _dbContext;
    private readonly ICurrentUser _currentUser;

    public ListAttachmentsHandler(
        IAppDbContext dbContext,
        ICurrentUser currentUser)
    {
        _dbContext = dbContext;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<AttachmentDto>> HandleAsync(
        ListAttachmentsQuery query,
        CancellationToken cancellationToken = default)
    {
        var attachments = await _dbContext.Attachments
            .AsNoTracking()
            .Where(att => att.HouseholdId == _currentUser.HouseholdId &&
                          att.OwnerType == query.OwnerType &&
                          att.OwnerId == query.OwnerId)
            .Select(att => new AttachmentDto(
                att.Id,
                att.OwnerType,
                att.OwnerId,
                att.StoragePath,
                att.ThumbnailPath,
                att.ContentType,
                att.SizeBytes,
                att.IsPrimary,
                att.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return attachments
            .OrderByDescending(att => att.IsPrimary)
            .ThenBy(att => att.CreatedAtUtc)
            .ToList();
    }
}
