using System.Security.Cryptography;
using HomeInventory.Application.Attachments;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Infrastructure.Persistence;
using HomeInventory.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace HomeInventory.Domain.Tests.Application.Attachments;

public sealed class AttachmentUseCasesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Guid _householdId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly TestClock _clock;
    private readonly AppDbContext _dbContext;
    private readonly CurrentUser _currentUser;
    private readonly string _storageDir;
    private readonly EncryptedPhotoStorageService _storageService;

    public AttachmentUseCasesTests()
    {
        SQLitePCL.Batteries_V2.Init();
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new AppDbContext(options, _householdId);
        _dbContext.Database.EnsureCreated();

        _currentUser = new CurrentUser(_userId, _householdId);
        _clock = new TestClock(new DateTimeOffset(2026, 10, 28, 12, 0, 0, TimeSpan.Zero));

        _storageDir = Path.Combine(Path.GetTempPath(), "HomeInventory_AppPhotoTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_storageDir);
        _storageService = new EncryptedPhotoStorageService(_storageDir, RandomNumberGenerator.GetBytes(32));
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _connection.Dispose();

        if (Directory.Exists(_storageDir))
        {
            try
            {
                Directory.Delete(_storageDir, true);
            }
            catch
            {
                // Limpieza best-effort
            }
        }
    }

    // --- CU-24: AttachPhoto ---

    [Fact]
    public async Task AttachPhoto_ValidItemPhoto_FirstPhotoBecomesPrimary()
    {
        var (itemId, _) = await CreateItemWithSpace();
        using var stream = CreateImageStream(400, 300);

        var handler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);
        var command = new AttachPhotoCommand(
            itemId,
            AttachmentOwnerType.Item,
            stream,
            "laptop.jpg",
            "image/jpeg",
            IsPrimary: false);

        var result = await handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(itemId, result.Value!.OwnerId);
        Assert.Equal(AttachmentOwnerType.Item, result.Value.OwnerType);
        Assert.True(result.Value.IsPrimary);

        var savedAttachment = await _dbContext.Attachments.FirstOrDefaultAsync(a => a.Id == result.Value.Id);
        Assert.NotNull(savedAttachment);
        Assert.True(savedAttachment!.IsPrimary);
    }

    [Fact]
    public async Task AttachPhoto_SecondPhotoNotPrimary_FirstPhotoRemainsPrimary()
    {
        var (itemId, _) = await CreateItemWithSpace();
        var handler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);

        using var stream1 = CreateImageStream(400, 300);
        var firstResult = await handler.HandleAsync(new AttachPhotoCommand(
            itemId, AttachmentOwnerType.Item, stream1, "first.jpg", "image/jpeg"));

        using var stream2 = CreateImageStream(500, 400);
        var secondResult = await handler.HandleAsync(new AttachPhotoCommand(
            itemId, AttachmentOwnerType.Item, stream2, "second.jpg", "image/jpeg", IsPrimary: false));

        Assert.True(secondResult.IsSuccess);
        Assert.False(secondResult.Value!.IsPrimary);

        var firstFromDb = await _dbContext.Attachments.FindAsync(firstResult.Value!.Id);
        Assert.NotNull(firstFromDb);
        Assert.True(firstFromDb!.IsPrimary);
    }

    [Fact]
    public async Task AttachPhoto_NewPrimaryPhoto_DemotesPreviousPrimary()
    {
        var (itemId, _) = await CreateItemWithSpace();
        var handler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);

        using var stream1 = CreateImageStream(400, 300);
        var firstResult = await handler.HandleAsync(new AttachPhotoCommand(
            itemId, AttachmentOwnerType.Item, stream1, "first.jpg", "image/jpeg"));

        using var stream2 = CreateImageStream(500, 400);
        var secondResult = await handler.HandleAsync(new AttachPhotoCommand(
            itemId, AttachmentOwnerType.Item, stream2, "second.jpg", "image/jpeg", IsPrimary: true));

        Assert.True(secondResult.IsSuccess);
        Assert.True(secondResult.Value!.IsPrimary);

        var firstFromDb = await _dbContext.Attachments.FindAsync(firstResult.Value!.Id);
        Assert.NotNull(firstFromDb);
        Assert.False(firstFromDb!.IsPrimary);
    }

    [Fact]
    public async Task AttachPhoto_SpacePhoto_Success()
    {
        var spaceId = await CreateSpace("Dormitorio");
        using var stream = CreateImageStream(600, 400);

        var handler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);
        var command = new AttachPhotoCommand(
            spaceId,
            AttachmentOwnerType.Space,
            stream,
            "dormitorio.png",
            "image/png");

        var result = await handler.HandleAsync(command);

        Assert.True(result.IsSuccess);
        Assert.Equal(spaceId, result.Value!.OwnerId);
        Assert.Equal(AttachmentOwnerType.Space, result.Value.OwnerType);
    }

    [Fact]
    public async Task AttachPhoto_OwnerNotFound_Fails()
    {
        using var stream = CreateImageStream(300, 300);
        var handler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);

        var result = await handler.HandleAsync(new AttachPhotoCommand(
            Guid.NewGuid(),
            AttachmentOwnerType.Item,
            stream,
            "fake.jpg",
            "image/jpeg"));

        Assert.True(result.IsFailure);
        Assert.Equal(AttachmentErrors.OwnerNotFound.Code, result.Error!.Code);
    }

    [Fact]
    public async Task AttachPhoto_InvalidContentType_Fails()
    {
        var (itemId, _) = await CreateItemWithSpace();
        using var stream = new MemoryStream([1, 2, 3]);
        var handler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);

        var result = await handler.HandleAsync(new AttachPhotoCommand(
            itemId,
            AttachmentOwnerType.Item,
            stream,
            "doc.pdf",
            "application/pdf"));

        Assert.True(result.IsFailure);
        Assert.Equal(AttachmentErrors.InvalidContentType.Code, result.Error!.Code);
    }

    // --- GetPhotoContent ---

    [Fact]
    public async Task GetPhotoContent_ExistingPhoto_ReturnsDecryptedBytes()
    {
        var (itemId, _) = await CreateItemWithSpace();
        var attachHandler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);
        using var stream = CreateImageStream(400, 300);

        var attachResult = await attachHandler.HandleAsync(new AttachPhotoCommand(
            itemId, AttachmentOwnerType.Item, stream, "test.jpg", "image/jpeg"));

        var getHandler = new GetPhotoContentHandler(_dbContext, _storageService, _currentUser);
        var getResult = await getHandler.HandleAsync(new GetPhotoContentQuery(attachResult.Value!.Id, Thumbnail: false));

        Assert.True(getResult.IsSuccess);
        Assert.NotNull(getResult.Value!.Bytes);
        Assert.True(getResult.Value.Bytes.Length > 0);
        Assert.Equal("image/jpeg", getResult.Value.ContentType);

        // Validar miniatura
        var thumbResult = await getHandler.HandleAsync(new GetPhotoContentQuery(attachResult.Value.Id, Thumbnail: true));
        Assert.True(thumbResult.IsSuccess);
        Assert.NotNull(thumbResult.Value!.Bytes);
    }

    [Fact]
    public async Task GetPhotoContent_NonExistent_ReturnsNotFound()
    {
        var getHandler = new GetPhotoContentHandler(_dbContext, _storageService, _currentUser);
        var result = await getHandler.HandleAsync(new GetPhotoContentQuery(Guid.NewGuid()));

        Assert.True(result.IsFailure);
        Assert.Equal(AttachmentErrors.NotFound.Code, result.Error!.Code);
    }

    // --- SetPrimaryPhoto ---

    [Fact]
    public async Task SetPrimaryPhoto_ChangesPrimaryCorrectly()
    {
        var (itemId, _) = await CreateItemWithSpace();
        var attachHandler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);

        using var stream1 = CreateImageStream(300, 300);
        var photo1 = await attachHandler.HandleAsync(new AttachPhotoCommand(itemId, AttachmentOwnerType.Item, stream1, "1.jpg", "image/jpeg"));

        using var stream2 = CreateImageStream(300, 300);
        var photo2 = await attachHandler.HandleAsync(new AttachPhotoCommand(itemId, AttachmentOwnerType.Item, stream2, "2.jpg", "image/jpeg", IsPrimary: false));

        var setPrimaryHandler = new SetPrimaryPhotoHandler(_dbContext, _currentUser, _clock);
        var result = await setPrimaryHandler.HandleAsync(new SetPrimaryPhotoCommand(photo2.Value!.Id));

        Assert.True(result.IsSuccess);

        var p1 = await _dbContext.Attachments.FindAsync(photo1.Value!.Id);
        var p2 = await _dbContext.Attachments.FindAsync(photo2.Value!.Id);
        Assert.False(p1!.IsPrimary);
        Assert.True(p2!.IsPrimary);
    }

    // --- DeletePhoto ---

    [Fact]
    public async Task DeletePhoto_PrimaryPhoto_PromotesNextPhotoAndDeletesFiles()
    {
        var (itemId, _) = await CreateItemWithSpace();
        var attachHandler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);

        using var stream1 = CreateImageStream(300, 300);
        var photo1 = await attachHandler.HandleAsync(new AttachPhotoCommand(itemId, AttachmentOwnerType.Item, stream1, "1.jpg", "image/jpeg"));

        using var stream2 = CreateImageStream(300, 300);
        var photo2 = await attachHandler.HandleAsync(new AttachPhotoCommand(itemId, AttachmentOwnerType.Item, stream2, "2.jpg", "image/jpeg", IsPrimary: false));

        var deleteHandler = new DeletePhotoHandler(_dbContext, _storageService, _currentUser, _clock);
        var deleteResult = await deleteHandler.HandleAsync(new DeletePhotoCommand(photo1.Value!.Id));

        Assert.True(deleteResult.IsSuccess);

        var p2 = await _dbContext.Attachments.FindAsync(photo2.Value!.Id);
        Assert.True(p2!.IsPrimary);

        var fullPath = Path.Combine(_storageDir, photo1.Value.StoragePath);
        Assert.False(File.Exists(fullPath));
    }

    // --- ListAttachments ---

    [Fact]
    public async Task ListAttachments_ReturnsOrderedByPrimary()
    {
        var (itemId, _) = await CreateItemWithSpace();
        var attachHandler = new AttachPhotoHandler(_dbContext, _storageService, _currentUser, _clock);

        using var s1 = CreateImageStream(300, 300);
        await attachHandler.HandleAsync(new AttachPhotoCommand(itemId, AttachmentOwnerType.Item, s1, "1.jpg", "image/jpeg"));

        using var s2 = CreateImageStream(300, 300);
        var photo2 = await attachHandler.HandleAsync(new AttachPhotoCommand(itemId, AttachmentOwnerType.Item, s2, "2.jpg", "image/jpeg", IsPrimary: true));

        var listHandler = new ListAttachmentsHandler(_dbContext, _currentUser);
        var list = await listHandler.HandleAsync(new ListAttachmentsQuery(itemId, AttachmentOwnerType.Item));

        Assert.Equal(2, list.Count);
        Assert.Equal(photo2.Value!.Id, list[0].Id);
        Assert.True(list[0].IsPrimary);
    }

    private static MemoryStream CreateImageStream(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.AliceBlue);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);

        var ms = new MemoryStream();
        data.SaveTo(ms);
        ms.Position = 0;
        return ms;
    }

    private async Task<Guid> CreateSpace(string name)
    {
        var result = Space.Create(
            _householdId,
            SpaceType.Home,
            name,
            null,
            null);

        var space = result.Value!;
        await _dbContext.Spaces.AddAsync(space);
        await _dbContext.SaveChangesAsync();
        return space.Id;
    }

    private async Task<(Guid ItemId, Guid SpaceId)> CreateItemWithSpace()
    {
        var spaceId = await CreateSpace("Cocina");

        var categoryResult = Category.Create(
            _householdId,
            "Alimentos",
            "box",
            "#00FF00",
            false,
            7);
        var category = categoryResult.Value!;
        await _dbContext.Categories.AddAsync(category);
        await _dbContext.SaveChangesAsync();

        var creation = Item.Create(
            _householdId,
            category.Id,
            "Leche",
            "Descremada 1L",
            UnitOfMeasure.Unit,
            2,
            spaceId,
            10,
            null,
            null,
            null,
            null);

        var itemCreation = creation.Value!;
        await _dbContext.Items.AddAsync(itemCreation.Item);
        await _dbContext.StockLots.AddAsync(itemCreation.FirstLot);
        await _dbContext.SaveChangesAsync();

        return (itemCreation.Item.Id, spaceId);
    }

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; }
    }
}
