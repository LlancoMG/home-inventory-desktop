using System.IO;
using HomeInventory.Application.Attachments;
using HomeInventory.Application.Categories;
using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Application.Loans;
using HomeInventory.Application.Notifications;
using HomeInventory.Application.Search;
using HomeInventory.Application.Spaces;
using HomeInventory.Application.Stock;
using HomeInventory.Application.Users;
using HomeInventory.Desktop.Data;
using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Desktop.Services;

public sealed class InventoryService : IInventoryService
{
    private static readonly Guid local_user_id = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly InventoryDatabase _database;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;
    private readonly IPhotoStorageService _photo_storage;

    public InventoryService(InventoryDatabase database)
        : this(database, new CurrentUser(local_user_id, database.HouseholdId))
    {
    }

    public InventoryService(InventoryDatabase database, ICurrentUser current_user)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _current_user = current_user ?? throw new ArgumentNullException(nameof(current_user));
        _clock = new SystemClock();
        _photo_storage = database.CreatePhotoStorageService();
    }

    public Guid HouseholdId => _database.HouseholdId;

    public HomeInventory.Domain.Users.UserRole CurrentRole => _current_user.Role;

    public string DatabasePath => _database.DatabasePath;

    public async Task<Result<IReadOnlyList<SpaceTreeItemDto>>> GetSpaceTreeAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new GetSpaceTreeHandler(db_context).HandleAsync(new GetSpaceTreeQuery(), cancellation_token);
    }

    public async Task<Result<SpaceContentsDto>> GetSpaceContentsAsync(
        Guid space_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new GetSpaceContentsHandler(db_context)
            .HandleAsync(new GetSpaceContentsQuery(space_id), cancellation_token);
    }

    public async Task<Result<IReadOnlyList<SpaceLayoutItemDto>>> GetSpaceLayoutAsync(
        Guid? root_space_id = null,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new GetSpaceLayoutHandler(db_context, new SpaceLayoutService())
            .HandleAsync(new GetSpaceLayoutQuery(root_space_id), cancellation_token);
    }

    public async Task<Result<IReadOnlyList<SpaceWallDto>>> GetSpaceOpeningsAsync(
        Guid space_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new GetSpaceOpeningsHandler(db_context)
            .HandleAsync(new GetSpaceOpeningsQuery(space_id), cancellation_token);
    }

    public async Task<Result> SaveSpaceOpeningsAsync(
        SaveSpaceOpeningsCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new SaveSpaceOpeningsHandler(db_context)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result<IReadOnlyList<SpaceItemCountDto>>> GetSpaceItemCountsAsync(
        IReadOnlyCollection<Guid> space_ids,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new GetSpaceItemCountsHandler(db_context)
            .HandleAsync(new GetSpaceItemCountsQuery(space_ids), cancellation_token);
    }

    public async Task<Result<IReadOnlyList<CategoryDto>>> GetCategoriesAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new ListCategoriesHandler(db_context)
            .HandleAsync(new ListCategoriesQuery(true), cancellation_token);
    }

    public async Task<Result<UserPreferencesDto>> GetPreferencesAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new GetPreferencesHandler(db_context, _current_user)
            .HandleAsync(cancellation_token);
    }

    public async Task<Result<UserPreferencesDto>> UpdatePreferencesAsync(
        UpdatePreferencesCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new UpdatePreferencesHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result<SearchResultsDto>> SearchAsync(
        string search_text,
        ItemStatusFilter? status_filter = null,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var search_service = new Fts5SearchService(db_context);
        return await new SearchItemsHandler(db_context, search_service, _clock)
            .HandleAsync(new SearchItemsQuery(search_text, StatusFilter: status_filter), cancellation_token);
    }

    public async Task<Result<IReadOnlyList<ItemListRowDto>>> ListItemsAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new ListItemsHandler(db_context, _clock)
            .HandleAsync(new ListItemsQuery(), cancellation_token);
    }

    public async Task<Result<ItemDetailDto>> GetItemDetailAsync(
        Guid item_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new GetItemDetailHandler(db_context)
            .HandleAsync(new GetItemDetailQuery(item_id), cancellation_token);
    }

    public async Task<Result<MovementHistoryDto>> GetMovementHistoryAsync(
        Guid item_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new GetMovementHistoryHandler(db_context)
            .HandleAsync(new GetMovementHistoryQuery(item_id), cancellation_token);
    }

    public async Task<Result<Guid>> CreateItemAsync(
        CreateItemCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new CreateItemHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);

        if (result.IsSuccess)
        {
            await IndexItemAsync(db_context, result.Value, cancellation_token);
        }

        return result;
    }

    public async Task<Result> UpdateItemAsync(
        UpdateItemCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new UpdateItemHandler(db_context, _clock)
            .HandleAsync(command, cancellation_token);

        if (result.IsSuccess)
        {
            await IndexItemAsync(db_context, command.ItemId, cancellation_token);
        }

        return result;
    }

    public async Task<Result> DeleteItemAsync(Guid item_id, CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new DeleteItemHandler(db_context, _current_user, _clock)
            .HandleAsync(new DeleteItemCommand(item_id), cancellation_token);
    }

    public async Task<Result> DeleteItemWithLotsAsync(Guid item_id, CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new DeleteItemHandler(db_context, _current_user, _clock)
            .HandleAsync(new DeleteItemCommand(item_id, DeleteActiveLots: true), cancellation_token);
    }

    public async Task<Result> DeleteLotAsync(
        DeleteLotCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new DeleteLotHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result<Guid>> AddStockAsync(
        AddStockCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new AddStockHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result> RemoveStockAsync(
        RemoveStockCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new RemoveStockHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result> AdjustStockAsync(
        AdjustStockCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new AdjustStockHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result> TransferLotAsync(
        TransferLotCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new TransferLotHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result> MoveItemAsync(
        MoveItemCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new MoveItemHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result<Guid>> CreateSpaceAsync(
        CreateSpaceCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new CreateSpaceHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result<Guid>> DuplicateSpaceAsync(
        DuplicateSpaceCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new DuplicateSpaceHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result<long>> UpdateSpaceAsync(
        UpdateSpaceCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new UpdateSpaceHandler(db_context, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result> MoveSpaceAsync(
        MoveSpaceCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new MoveSpaceHandler(db_context, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result> DeleteSpaceAsync(
        Guid space_id,
        bool cascade = false,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new DeleteSpaceHandler(db_context, _clock)
            .HandleAsync(new DeleteSpaceCommand(space_id, cascade), cancellation_token);
    }

    public async Task<Result<AttachmentDto>> AttachItemPhotoAsync(
        Guid item_id,
        string file_path,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(file_path) || !File.Exists(file_path))
        {
            return Result<AttachmentDto>.Failure(new Error(
                "Attachment.FileNotFound",
                "No se encontró el archivo de imagen seleccionado.",
                ErrorType.Validation));
        }

        await using var db_context = _database.CreateContext(_current_user.UserId);
        await using var image_stream = File.OpenRead(file_path);
        var handler = new AttachPhotoHandler(db_context, _photo_storage, _current_user, _clock);
        return await handler.HandleAsync(
            new AttachPhotoCommand(
                item_id,
                AttachmentOwnerType.Item,
                image_stream,
                Path.GetFileName(file_path),
                ResolveContentType(file_path),
                IsPrimary: true),
            cancellation_token);
    }

    public async Task<Result<IReadOnlyList<LoanDto>>> GetLoansAsync(
        LoanStatus? status = null,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new ListLoansHandler(db_context, _clock)
            .HandleAsync(new ListLoansQuery(status), cancellation_token);
    }

    public async Task<Result<IReadOnlyList<ContactDto>>> GetContactsAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new ListContactsHandler(db_context)
            .HandleAsync(new ListContactsQuery(), cancellation_token);
    }

    public async Task<Result<IReadOnlyList<LendableLotDto>>> GetLendableLotsAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new ListLendableLotsHandler(db_context)
            .HandleAsync(new ListLendableLotsQuery(), cancellation_token);
    }

    public async Task<Result<ContactDto>> CreateContactAsync(
        CreateContactCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new CreateContactHandler(db_context)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result<Guid>> LendItemAsync(
        LendItemCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new LendItemHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result<Guid>> ReturnLoanAsync(
        ReturnLoanCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new ReturnLoanHandler(db_context, _current_user, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result> DeleteLoanAsync(
        DeleteLoanCommand command,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new DeleteLoanHandler(db_context, _clock)
            .HandleAsync(command, cancellation_token);
    }

    public async Task<Result<IReadOnlyList<NotificationDto>>> GetNotificationsAsync(
        bool only_unread = false,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new ListNotificationsHandler(db_context, _current_user, _clock)
            .HandleAsync(new ListNotificationsQuery(only_unread), cancellation_token);
    }

    public async Task<Result<int>> MarkAllNotificationsAsReadAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new MarkAllNotificationsAsReadHandler(db_context, _current_user, _clock)
            .HandleAsync(cancellation_token);
    }

    public async Task<Result> MarkNotificationAsReadAsync(
        Guid notification_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new MarkNotificationAsReadHandler(db_context, _current_user, _clock)
            .HandleAsync(new MarkNotificationAsReadCommand(notification_id), cancellation_token);
    }

    public async Task<Result> SnoozeNotificationAsync(
        Guid notification_id,
        DateTimeOffset snoozed_until_utc,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new SnoozeNotificationHandler(db_context, _current_user, _clock)
            .HandleAsync(
                new SnoozeNotificationCommand(notification_id, snoozed_until_utc),
                cancellation_token);
    }

    public async Task<Result> DismissNotificationAsync(
        Guid notification_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new DismissNotificationHandler(db_context, _current_user, _clock)
            .HandleAsync(new DismissNotificationCommand(notification_id), cancellation_token);
    }

    public async Task<Result<PhotoContentDto>> GetPrimaryItemPhotoAsync(
        Guid item_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var attachments = await new ListAttachmentsHandler(db_context, _current_user)
            .HandleAsync(new ListAttachmentsQuery(item_id, AttachmentOwnerType.Item), cancellation_token);

        var primary_attachment = attachments.FirstOrDefault(attachment => attachment.IsPrimary)
            ?? attachments.FirstOrDefault();

        if (primary_attachment is null)
        {
            return Result<PhotoContentDto>.Failure(new Error(
                "Attachment.NotFound",
                "El artículo todavía no tiene fotos.",
                ErrorType.NotFound));
        }

        return await new GetPhotoContentHandler(db_context, _photo_storage, _current_user)
            .HandleAsync(new GetPhotoContentQuery(primary_attachment.Id, false), cancellation_token);
    }

    private static async Task IndexItemAsync(
        AppDbContext db_context,
        Guid item_id,
        CancellationToken cancellation_token)
    {
        var item = await db_context.Items
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == item_id, cancellation_token);

        if (item is null)
        {
            return;
        }

        var category_name = await db_context.Categories
            .AsNoTracking()
            .Where(category => category.Id == item.CategoryId)
            .Select(category => category.Name)
            .FirstOrDefaultAsync(cancellation_token) ?? string.Empty;

        var location_path = await BuildLocationPathAsync(db_context, item_id, cancellation_token);
        await new Fts5SearchService(db_context)
            .IndexItemAsync(db_context, item, category_name, location_path, cancellation_token);
    }

    private static async Task<string> BuildLocationPathAsync(
        AppDbContext db_context,
        Guid item_id,
        CancellationToken cancellation_token)
    {
        var lots = await db_context.StockLots
            .AsNoTracking()
            .Where(lot => lot.ItemId == item_id && lot.Status == StockLotStatus.Active)
            .ToListAsync(cancellation_token);

        if (lots.Count == 0)
        {
            return string.Empty;
        }

        var spaces = await db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);

        var paths = new List<string>();
        foreach (var space_id in lots.Select(lot => lot.SpaceId).Distinct())
        {
            if (!spaces.TryGetValue(space_id, out var current_space))
            {
                continue;
            }

            var parts = new List<string>();
            var visited_ids = new HashSet<Guid>();
            Space? space = current_space;
            while (space is not null && visited_ids.Add(space.Id))
            {
                parts.Add(space.Name);
                space = space.ParentId.HasValue && spaces.TryGetValue(space.ParentId.Value, out var parent)
                    ? parent
                    : null;
            }

            parts.Reverse();
            paths.Add(string.Join(" › ", parts));
        }

        return string.Join("; ", paths);
    }

    private static string ResolveContentType(string file_path) =>
        Path.GetExtension(file_path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
}
