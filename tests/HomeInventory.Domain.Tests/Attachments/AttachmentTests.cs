using HomeInventory.Domain.Attachments;

namespace HomeInventory.Domain.Tests.Attachments;

public sealed class AttachmentTests
{
    private readonly Guid _householdId = Guid.NewGuid();
    private readonly Guid _ownerId = Guid.NewGuid();

    [Fact]
    public void Create_ValidParameters_InstantiatesSuccessfully()
    {
        var attachment = Attachment.Create(
            _householdId,
            AttachmentOwnerType.Item,
            _ownerId,
            "photos/full.enc",
            "photos/thumb.enc",
            "image/jpeg",
            1024,
            is_primary: true);

        Assert.NotEqual(Guid.Empty, attachment.Id);
        Assert.Equal(_householdId, attachment.HouseholdId);
        Assert.Equal(AttachmentOwnerType.Item, attachment.OwnerType);
        Assert.Equal(_ownerId, attachment.OwnerId);
        Assert.Equal("photos/full.enc", attachment.StoragePath);
        Assert.Equal("photos/thumb.enc", attachment.ThumbnailPath);
        Assert.Equal("image/jpeg", attachment.ContentType);
        Assert.Equal(1024, attachment.SizeBytes);
        Assert.True(attachment.IsPrimary);
        Assert.Equal(1, attachment.Version);
        Assert.Null(attachment.DeletedAtUtc);
    }

    [Fact]
    public void Create_EmptyHouseholdId_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            Attachment.Create(
                Guid.Empty,
                AttachmentOwnerType.Item,
                _ownerId,
                "photos/full.enc",
                "photos/thumb.enc",
                "image/jpeg",
                1024));
    }

    [Fact]
    public void Create_EmptyOwnerId_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            Attachment.Create(
                _householdId,
                AttachmentOwnerType.Item,
                Guid.Empty,
                "photos/full.enc",
                "photos/thumb.enc",
                "image/jpeg",
                1024));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_InvalidStoragePath_ThrowsArgumentException(string storagePath)
    {
        Assert.Throws<ArgumentException>(() =>
            Attachment.Create(
                _householdId,
                AttachmentOwnerType.Item,
                _ownerId,
                storagePath,
                "photos/thumb.enc",
                "image/jpeg",
                1024));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_InvalidThumbnailPath_ThrowsArgumentException(string thumbnailPath)
    {
        Assert.Throws<ArgumentException>(() =>
            Attachment.Create(
                _householdId,
                AttachmentOwnerType.Item,
                _ownerId,
                "photos/full.enc",
                thumbnailPath,
                "image/jpeg",
                1024));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_InvalidContentType_ThrowsArgumentException(string contentType)
    {
        Assert.Throws<ArgumentException>(() =>
            Attachment.Create(
                _householdId,
                AttachmentOwnerType.Item,
                _ownerId,
                "photos/full.enc",
                "photos/thumb.enc",
                contentType,
                1024));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Create_InvalidSizeBytes_ThrowsArgumentOutOfRangeException(long sizeBytes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Attachment.Create(
                _householdId,
                AttachmentOwnerType.Item,
                _ownerId,
                "photos/full.enc",
                "photos/thumb.enc",
                "image/jpeg",
                sizeBytes));
    }

    [Fact]
    public void SetPrimary_StateChanged_UpdatesVersionAndTimestamp()
    {
        var attachment = Attachment.Create(
            _householdId,
            AttachmentOwnerType.Item,
            _ownerId,
            "photos/full.enc",
            "photos/thumb.enc",
            "image/jpeg",
            1024,
            is_primary: false);

        var updateTime = DateTimeOffset.UtcNow.AddMinutes(5);
        attachment.SetPrimary(true, updateTime);

        Assert.True(attachment.IsPrimary);
        Assert.Equal(2, attachment.Version);
        Assert.Equal(updateTime, attachment.UpdatedAtUtc);
    }

    [Fact]
    public void SetPrimary_SameState_DoesNotModifyVersion()
    {
        var attachment = Attachment.Create(
            _householdId,
            AttachmentOwnerType.Item,
            _ownerId,
            "photos/full.enc",
            "photos/thumb.enc",
            "image/jpeg",
            1024,
            is_primary: true);

        attachment.SetPrimary(true, DateTimeOffset.UtcNow);

        Assert.Equal(1, attachment.Version);
    }

    [Fact]
    public void Delete_SetsDeletedAtUtcAndIncrementsVersion()
    {
        var attachment = Attachment.Create(
            _householdId,
            AttachmentOwnerType.Space,
            _ownerId,
            "photos/full.enc",
            "photos/thumb.enc",
            "image/jpeg",
            1024,
            is_primary: true);

        var deleteTime = DateTimeOffset.UtcNow.AddHours(1);
        attachment.Delete(deleteTime);

        Assert.Equal(deleteTime, attachment.DeletedAtUtc);
        Assert.Equal(deleteTime, attachment.UpdatedAtUtc);
        Assert.Equal(2, attachment.Version);
    }
}
