using System.Globalization;
using System.IO;
using System.Text;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Attachments;
using HomeInventory.Application.Categories;
using HomeInventory.Application.Common;
using HomeInventory.Application.Items;
using HomeInventory.Application.Loans;
using HomeInventory.Application.Stock;
using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Loans;
using HomeInventory.Domain.Notifications;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using HomeInventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Infrastructure.Hosting;

/// <summary>
/// Adaptador de <see cref="IAssistantInventory"/> sobre la base local y los
/// casos de uso de Application. No hace llamadas HTTP a la API local.
/// </summary>
public sealed class AssistantInventoryAdapter : IAssistantInventory
{
    private const int search_limit = 50;
    private static readonly Guid local_user_id = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly string[] food_category_keywords =
    [
        "aceite",
        "aderezo",
        "alimento",
        "almacen",
        "arroz",
        "azucar",
        "bebida",
        "cafe",
        "caldo",
        "carne",
        "cereal",
        "comida",
        "condiment",
        "congelad",
        "conserva",
        "despensa",
        "endulzante",
        "especi",
        "fiambre",
        "fruta",
        "harina",
        "huevo",
        "infusion",
        "lacte",
        "legumbre",
        "levadura",
        "panific",
        "pasta",
        "pescado",
        "postre",
        "queso",
        "reposteria",
        "salsa",
        "snack",
        "verdura",
        "vinagre",
        "yogur"
    ];

    private static readonly string[] non_food_category_keywords =
    [
        "animal",
        "gato",
        "higiene",
        "limpieza",
        "mascota",
        "perro"
    ];

    private readonly IInventoryStore _database;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public AssistantInventoryAdapter(
        IInventoryStore database,
        ICurrentUser? current_user = null,
        IClock? clock = null)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _current_user = current_user ?? new CurrentUser(local_user_id, database.HouseholdId);
        _clock = clock ?? new SystemClock();
    }

    public async Task<Result<IReadOnlyList<AssistantItemMatch>>> SearchAsync(
        string query,
        CancellationToken cancellation_token = default)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return Result<IReadOnlyList<AssistantItemMatch>>.Success([]);
        }

        await using var db_context = _database.CreateContext(_current_user.UserId);

        var barcode_ids = await db_context.Items
            .AsNoTracking()
            .Where(item => item.Barcode == trimmed)
            .Select(item => item.Id)
            .ToListAsync(cancellation_token);

        var normalized_query = NormalizeComparison(trimmed);
        var all_item_headers = await db_context.Items
            .AsNoTracking()
            .Select(item => new { item.Id, item.Name })
            .ToListAsync(cancellation_token);
        var name_ids = all_item_headers
            .Where(item =>
            {
                var normalized_name = NormalizeComparison(item.Name);
                return string.Equals(normalized_name, normalized_query, StringComparison.Ordinal)
                    || normalized_name.Contains(normalized_query, StringComparison.Ordinal);
            })
            .Select(item => item.Id)
            .ToList();

        var fts_query = SanitizeFtsQuery(trimmed);
        var fts_ids = fts_query.Length > 0
            ? (await new Fts5SearchService(db_context).SearchAsync(
                    fts_query,
                    search_limit,
                    cancellation_token))
                .Select(result => result.ItemId)
                .ToList()
            : [];

        var item_ids = barcode_ids
            .Concat(name_ids)
            .Concat(fts_ids)
            .Distinct()
            .Take(search_limit)
            .ToList();

        if (item_ids.Count == 0)
        {
            return Result<IReadOnlyList<AssistantItemMatch>>.Success([]);
        }

        var items = await db_context.Items
            .AsNoTracking()
            .Where(item => item_ids.Contains(item.Id))
            .ToListAsync(cancellation_token);

        var categories = await db_context.Categories
            .AsNoTracking()
            .Where(category => items.Select(item => item.CategoryId).Contains(category.Id))
            .ToDictionaryAsync(category => category.Id, cancellation_token);

        var lots = await db_context.StockLots
            .AsNoTracking()
            .Where(lot => item_ids.Contains(lot.ItemId) && lot.Status == StockLotStatus.Active)
            .ToListAsync(cancellation_token);

        var spaces = await db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);

        var order = item_ids
            .Select((id, index) => (id, index))
            .ToDictionary(pair => pair.id, pair => pair.index);

        var matches = new List<AssistantItemMatch>(items.Count);
        foreach (var item in items.OrderBy(entry => order.TryGetValue(entry.Id, out var idx) ? idx : int.MaxValue))
        {
            var item_lots = lots
                .Where(lot => lot.ItemId == item.Id)
                .Select(lot => new AssistantItemLot(
                    lot.Id,
                    lot.SpaceId,
                    BuildSpacePath(lot.SpaceId, spaces),
                    lot.Quantity,
                    lot.ExpiryDate))
                .ToList();

            var distinct_paths = item_lots
                .Select(lot => lot.SpacePath)
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var location_path = distinct_paths.Count == 0
                ? "Sin ubicación"
                : string.Join("; ", distinct_paths);

            var category_name = categories.TryGetValue(item.CategoryId, out var category)
                ? category.Name
                : string.Empty;

            matches.Add(new AssistantItemMatch(
                item.Id,
                item.Name,
                category_name,
                location_path,
                item_lots.Sum(lot => lot.Quantity),
                item.Unit,
                item.MinimumStock,
                item_lots)
            {
                Barcode = item.Barcode
            });
        }

        // Se suman los préstamos abiertos para que la búsqueda diga quién lo tiene.
        var open_loans = await LoadOpenLoansAsync(db_context, item_ids, spaces, cancellation_token);
        if (open_loans.Count > 0)
        {
            matches = matches
                .Select(match =>
                {
                    var item_loans = open_loans.Where(loan => loan.ItemId == match.ItemId).ToList();
                    return match with
                    {
                        OpenLoans = item_loans,
                        // Si todo está prestado no queda lote en casa: se dice dónde está.
                        LocationPath = match.TotalQuantity == 0 && item_loans.Count > 0
                            ? "Todo prestado"
                            : match.LocationPath
                    };
                })
                .ToList();
        }

        return Result<IReadOnlyList<AssistantItemMatch>>.Success(matches);
    }

    public async Task<Result<IReadOnlyList<AssistantDestination>>> ListRecentDestinationsAsync(
        int limit,
        CancellationToken cancellation_token = default)
    {
        if (limit <= 0)
        {
            return Result<IReadOnlyList<AssistantDestination>>.Success([]);
        }

        await using var db_context = _database.CreateContext(_current_user.UserId);
        var spaces = await db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);

        var leaf_spaces = GetDestinationCandidates(spaces, include_non_leaf_fallback: false);
        if (leaf_spaces.Count == 0)
        {
            leaf_spaces = GetDestinationCandidates(spaces, include_non_leaf_fallback: true);
        }

        if (leaf_spaces.Count == 0)
        {
            return Result<IReadOnlyList<AssistantDestination>>.Success([]);
        }

        var leaf_ids = leaf_spaces.Select(space => space.Id).ToHashSet();
        var lot_timestamps = await db_context.StockLots
            .AsNoTracking()
            .Where(lot => leaf_ids.Contains(lot.SpaceId))
            .Select(lot => new { lot.SpaceId, lot.UpdatedAtUtc })
            .ToListAsync(cancellation_token);

        var last_used_by_space = lot_timestamps
            .GroupBy(entry => entry.SpaceId)
            .ToDictionary(
                group => group.Key,
                group => group.Max(entry => entry.UpdatedAtUtc));

        var destinations = leaf_spaces
            .OrderByDescending(space => last_used_by_space.TryGetValue(space.Id, out var used_at)
                ? used_at
                : DateTimeOffset.MinValue)
            .ThenBy(space => space.SortOrder)
            .ThenBy(space => space.Name, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(space => new AssistantDestination(
                space.Id,
                space.Name,
                BuildSpacePath(space.Id, spaces)))
            .ToArray();

        return Result<IReadOnlyList<AssistantDestination>>.Success(destinations);
    }

    public async Task<Result<IReadOnlyList<AssistantDestination>>> FindDestinationsAsync(
        string query,
        CancellationToken cancellation_token = default)
    {
        var normalized_query = NormalizeComparison(query ?? string.Empty);
        if (normalized_query.Length == 0)
        {
            return Result<IReadOnlyList<AssistantDestination>>.Success([]);
        }

        await using var db_context = _database.CreateContext(_current_user.UserId);
        var spaces = await db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);

        var leaf_ids = GetLeafIds(spaces);
        var matches = spaces.Values
            .Where(space => space.Type != SpaceType.Home)
            .Select(space => new
            {
                Space = space,
                IsLeaf = leaf_ids.Contains(space.Id),
                Path = BuildSpacePath(space.Id, spaces),
                NormalizedName = NormalizeComparison(space.Name)
            })
            .Select(entry => new
            {
                entry.Space,
                entry.IsLeaf,
                entry.Path,
                entry.NormalizedName,
                NormalizedPath = NormalizeComparison(entry.Path)
            })
            .Where(entry =>
                entry.NormalizedName.Contains(normalized_query, StringComparison.Ordinal) ||
                entry.NormalizedPath.Contains(normalized_query, StringComparison.Ordinal))
            .OrderByDescending(entry => string.Equals(entry.NormalizedName, normalized_query, StringComparison.Ordinal))
            .ThenByDescending(entry => entry.NormalizedName.StartsWith(normalized_query, StringComparison.Ordinal))
            .ThenByDescending(entry => entry.IsLeaf)
            .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new AssistantDestination(
                entry.Space.Id,
                entry.Space.Name,
                entry.Path))
            .ToArray();

        return Result<IReadOnlyList<AssistantDestination>>.Success(matches);
    }

    public async Task<Result<IReadOnlyList<AssistantCategoryOption>>> ListCategoriesAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new ListCategoriesHandler(db_context)
            .HandleAsync(new ListCategoriesQuery(IncludeFields: true), cancellation_token);
        if (result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantCategoryOption>>.Failure(result.Error!);
        }

        var options = result.Value!
            .Select(category => new AssistantCategoryOption(category.Id, category.Name)
            {
                Fields = category.Fields
                    .Select(field => new AssistantCategoryField(
                        field.Key,
                        field.Label,
                        field.DataType,
                        field.Options))
                    .ToArray()
            })
            .ToArray();

        return Result<IReadOnlyList<AssistantCategoryOption>>.Success(options);
    }

    public async Task<Result<Guid>> CreateItemAsync(
        AssistantNewItem item,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new CreateItemHandler(db_context, _current_user, _clock)
            .HandleAsync(
                new CreateItemCommand(
                    item.CategoryId,
                    item.Name,
                    item.Description,
                    item.Unit,
                    item.MinimumStock,
                    item.DestinationSpaceId,
                    item.Quantity,
                    item.ExpiryDate,
                    item.Barcode,
                    item.Brand,
                    item.ExtraData),
                cancellation_token);

        if (result.IsSuccess)
        {
            await new ItemSearchIndexer(db_context)
                .IndexItemAsync(result.Value, cancellation_token);
        }

        return result;
    }

    public async Task<Result> AddStockAsync(
        AssistantStockAddition addition,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(addition);

        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new AddStockHandler(db_context, _current_user, _clock)
            .HandleAsync(
                new AddStockCommand(
                    addition.ItemId,
                    addition.SpaceId,
                    addition.Quantity,
                    addition.ExpiryDate),
                cancellation_token);

        if (result.IsFailure)
        {
            return Result.Failure(result.Error!);
        }

        await new ItemSearchIndexer(db_context)
            .IndexItemAsync(addition.ItemId, cancellation_token);

        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<AssistantFoodItem>>> ListFoodItemsAsync(
        int limit,
        CancellationToken cancellation_token = default)
    {
        if (limit <= 0)
        {
            return Result<IReadOnlyList<AssistantFoodItem>>.Success([]);
        }

        await using var db_context = _database.CreateContext(_current_user.UserId);
        var categories = await db_context.Categories
            .AsNoTracking()
            .Select(category => new { category.Id, category.Name })
            .ToListAsync(cancellation_token);
        var food_category_ids = categories
            .Where(category => IsFoodCategory(category.Name))
            .Select(category => category.Id)
            .ToHashSet();

        if (food_category_ids.Count == 0)
        {
            return Result<IReadOnlyList<AssistantFoodItem>>.Success([]);
        }

        var items = await db_context.Items
            .AsNoTracking()
            .Where(item => food_category_ids.Contains(item.CategoryId))
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.Unit
            })
            .ToListAsync(cancellation_token);
        if (items.Count == 0)
        {
            return Result<IReadOnlyList<AssistantFoodItem>>.Success([]);
        }

        var item_ids = items.Select(item => item.Id).ToHashSet();
        var lots = await db_context.StockLots
            .AsNoTracking()
            .Where(lot => item_ids.Contains(lot.ItemId)
                && lot.Status == StockLotStatus.Active
                && lot.Quantity > 0m)
            .Select(lot => new { lot.ItemId, lot.Quantity, lot.ExpiryDate })
            .ToListAsync(cancellation_token);

        var food_items = new List<AssistantFoodItem>();
        foreach (var item in items)
        {
            var item_lots = lots
                .Where(lot => lot.ItemId == item.Id)
                .ToList();
            var quantity = item_lots.Sum(lot => lot.Quantity);
            if (quantity <= 0m)
            {
                continue;
            }

            var expiry = item_lots
                .Where(lot => lot.ExpiryDate.HasValue)
                .Select(lot => lot.ExpiryDate)
                .Min();

            food_items.Add(new AssistantFoodItem(
                item.Name,
                quantity,
                item.Unit,
                expiry));
        }

        var ordered = food_items
            .OrderBy(item => item.ExpiryDate is null)
            .ThenBy(item => item.ExpiryDate ?? DateOnly.MaxValue)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToArray();

        return Result<IReadOnlyList<AssistantFoodItem>>.Success(ordered);
    }

    public async Task<Result<AssistantExpiryReport>> ListExpiringAsync(
        int? days,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);

        var horizon = days;
        if (horizon is null)
        {
            var settings = await db_context.AlertSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellation_token);
            horizon = settings?.ExpiryAlertDays ?? AlertSettings.default_expiry_alert_days;
        }

        var window = Math.Clamp(horizon.Value, 0, AssistantExpiryPlanner.maximum_days);
        var today = DateOnly.FromDateTime(_clock.UtcNow.ToLocalTime().DateTime);
        var until = today.AddDays(window);

        var lots = await db_context.StockLots
            .AsNoTracking()
            .Where(lot => lot.Status == StockLotStatus.Active
                && lot.Quantity > 0m
                && lot.ExpiryDate != null
                && lot.ExpiryDate <= until)
            .Select(lot => new { lot.ItemId, lot.SpaceId, lot.Quantity, lot.ExpiryDate })
            .ToListAsync(cancellation_token);
        if (lots.Count == 0)
        {
            return Result<AssistantExpiryReport>.Success(
                new AssistantExpiryReport(today, window, []));
        }

        var item_ids = lots.Select(lot => lot.ItemId).ToHashSet();
        var items = await db_context.Items
            .AsNoTracking()
            .Where(item => item_ids.Contains(item.Id))
            .Select(item => new { item.Id, item.Name, item.Unit })
            .ToDictionaryAsync(item => item.Id, cancellation_token);
        var spaces = await db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);

        var expiring = lots
            .Where(lot => items.ContainsKey(lot.ItemId))
            .Select(lot => new AssistantExpiringLot(
                items[lot.ItemId].Name,
                lot.Quantity,
                items[lot.ItemId].Unit,
                lot.ExpiryDate!.Value,
                BuildSpacePath(lot.SpaceId, spaces)))
            .OrderBy(lot => lot.ExpiryDate)
            .ThenBy(lot => lot.ItemName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return Result<AssistantExpiryReport>.Success(
            new AssistantExpiryReport(today, window, expiring));
    }

    public async Task<Result> AttachItemPhotoAsync(
        Guid item_id,
        AssistantPhotoContent photo,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(photo);
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var handler = new AttachPhotoHandler(
            db_context,
            _database.CreatePhotoStorageService(),
            _current_user,
            _clock);
        using var stream = new MemoryStream(photo.JpegBytes, writable: false);
        var attached = await handler.HandleAsync(
            new AttachPhotoCommand(
                item_id,
                AttachmentOwnerType.Item,
                stream,
                "telegram.jpg",
                photo.MimeType),
            cancellation_token);
        return attached.IsSuccess
            ? Result.Success()
            : Result.Failure(attached.Error!);
    }

    public async Task<Result> UpdateItemAsync(
        AssistantItemUpdate update,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        await using var db_context = _database.CreateContext(_current_user.UserId);
        var item = await db_context.Items
            .FirstOrDefaultAsync(
                candidate => candidate.Id == update.ItemId,
                cancellation_token);
        if (item is null)
        {
            return Result.Failure(ItemErrors.NotFound);
        }

        var result = await new UpdateItemHandler(db_context, _clock)
            .HandleAsync(
                new UpdateItemCommand(
                    item.Id,
                    item.Name,
                    update.Description ?? item.Description,
                    item.Unit,
                    update.MinimumStock ?? item.MinimumStock,
                    item.Barcode,
                    update.Brand ?? item.Brand,
                    item.ExpiryAlertDaysOverride,
                    item.PurchasePrice,
                    item.PurchaseDate,
                    item.WarrantyUntil,
                    item.SerialNumber,
                    item.Tags,
                    item.Notes,
                    MergeExtraData(item.ExtraData, update.ExtraData),
                    item.Version),
                cancellation_token);
        if (result.IsFailure)
        {
            return Result.Failure(result.Error!);
        }

        await new ItemSearchIndexer(db_context)
            .IndexItemAsync(item.Id, cancellation_token);
        return Result.Success();
    }

    public async Task<Result> SetItemQuantityAsync(
        Guid item_id,
        decimal quantity,
        UnitOfMeasure unit,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new SetItemStockHandler(
                db_context,
                _current_user,
                _clock)
            .HandleAsync(
                new SetItemStockCommand(item_id, quantity, unit),
                cancellation_token);
        if (result.IsFailure)
        {
            return result;
        }

        await new ItemSearchIndexer(db_context)
            .IndexItemAsync(item_id, cancellation_token);
        return Result.Success();
    }

    public async Task<Result> SetItemExpiryAsync(
        Guid item_id,
        DateOnly expiry_date,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var lots = await db_context.StockLots
            .Where(lot => lot.ItemId == item_id
                && lot.Status == StockLotStatus.Active)
            .ToListAsync(cancellation_token);
        if (lots.Count != 1)
        {
            return Result.Failure(AssistantErrors.EditRequiresSingleLot);
        }

        return await new SetLotExpiryHandler(db_context, _clock)
            .HandleAsync(
                new SetLotExpiryCommand(lots[0].Id, expiry_date),
                cancellation_token);
    }

    public async Task<Result> ChangeItemCategoryAsync(
        Guid item_id,
        Guid category_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new ChangeItemCategoryHandler(db_context, _clock)
            .HandleAsync(
                new ChangeItemCategoryCommand(item_id, category_id),
                cancellation_token);
        if (result.IsFailure)
        {
            return result;
        }

        await new ItemSearchIndexer(db_context)
            .IndexItemAsync(item_id, cancellation_token);
        return Result.Success();
    }

    /// <summary>
    /// Borrado lógico reutilizando el caso de uso existente. Para poder eliminar
    /// un artículo con stock, primero se descuenta cada lote activo con el
    /// movimiento de salida correspondiente; así el borrado sigue siendo
    /// recuperable y el historial queda consistente.
    /// </summary>
    public async Task<Result> DeleteItemAsync(
        Guid item_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var active_lots = await db_context.StockLots
            .Where(lot => lot.ItemId == item_id
                && lot.Status == StockLotStatus.Active
                && lot.Quantity > 0m)
            .ToListAsync(cancellation_token);

        foreach (var lot in active_lots)
        {
            var remove_result = await new RemoveStockHandler(
                    db_context,
                    _current_user,
                    _clock)
                .HandleAsync(
                    new RemoveStockCommand(
                        lot.Id,
                        lot.Quantity,
                        "Eliminación desde el asistente"),
                    cancellation_token);
            if (remove_result.IsFailure)
            {
                return remove_result;
            }
        }

        var delete_result = await new DeleteItemHandler(
                db_context,
                _current_user,
                _clock)
            .HandleAsync(new DeleteItemCommand(item_id), cancellation_token);
        if (delete_result.IsFailure)
        {
            return delete_result;
        }

        return Result.Success();
    }

    public async Task<Result> MoveItemAsync(
        Guid item_id,
        Guid destination_space_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new MoveItemHandler(db_context, _current_user, _clock)
            .HandleAsync(
                new MoveItemCommand(item_id, destination_space_id),
                cancellation_token);
        if (result.IsFailure)
        {
            return result;
        }

        await new ItemSearchIndexer(db_context)
            .IndexItemAsync(item_id, cancellation_token);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<AssistantContact>>> ListContactsAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new ListContactsHandler(db_context)
            .HandleAsync(new ListContactsQuery(), cancellation_token);
        if (result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantContact>>.Failure(result.Error!);
        }

        return Result<IReadOnlyList<AssistantContact>>.Success(result.Value!
            .Select(contact => new AssistantContact(contact.Id, contact.Name))
            .ToList());
    }

    public async Task<Result<AssistantContact>> CreateContactAsync(
        string name,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new CreateContactHandler(db_context)
            .HandleAsync(new CreateContactCommand(name), cancellation_token);
        return result.IsFailure
            ? Result<AssistantContact>.Failure(result.Error!)
            : Result<AssistantContact>.Success(new AssistantContact(result.Value!.Id, result.Value.Name));
    }

    public async Task<Result<Guid>> LendAsync(
        AssistantNewLoan loan,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var result = await new LendItemHandler(db_context, _current_user, _clock)
            .HandleAsync(
                new LendItemCommand(loan.LotId, loan.ContactId, loan.Quantity, loan.ExpectedReturnDate),
                cancellation_token);
        if (result.IsFailure)
        {
            return result;
        }

        // El préstamo cambia el stock; se reindexa para que la búsqueda muestre la cantidad nueva.
        var item_id = await db_context.StockLots
            .Where(lot => lot.Id == loan.LotId)
            .Select(lot => lot.ItemId)
            .FirstOrDefaultAsync(cancellation_token);
        if (item_id != Guid.Empty)
        {
            await new ItemSearchIndexer(db_context)
                .IndexItemAsync(item_id, cancellation_token);
        }

        return result;
    }

    public async Task<Result<IReadOnlyList<AssistantLoanInfo>>> ListOpenLoansAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var spaces = await db_context.Spaces
            .AsNoTracking()
            .ToDictionaryAsync(space => space.Id, cancellation_token);
        var loans = await LoadOpenLoansAsync(db_context, null, spaces, cancellation_token);
        return Result<IReadOnlyList<AssistantLoanInfo>>.Success(loans);
    }

    public async Task<Result> ReturnLoanAsync(
        Guid loan_id,
        Guid destination_space_id,
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        var item_id = await db_context.Loans
            .Where(loan => loan.Id == loan_id)
            .Select(loan => loan.ItemId)
            .FirstOrDefaultAsync(cancellation_token);
        var result = await new ReturnLoanHandler(db_context, _current_user, _clock)
            .HandleAsync(new ReturnLoanCommand(loan_id, destination_space_id), cancellation_token);
        if (result.IsFailure)
        {
            return Result.Failure(result.Error!);
        }

        if (item_id != Guid.Empty)
        {
            await new ItemSearchIndexer(db_context)
                .IndexItemAsync(item_id, cancellation_token);
        }

        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<HomeInventory.Application.Notifications.NotificationDto>>> ListNotificationsAsync(
        CancellationToken cancellation_token = default)
    {
        await using var db_context = _database.CreateContext(_current_user.UserId);
        return await new HomeInventory.Application.Notifications.ListNotificationsHandler(db_context, _current_user, _clock)
            .HandleAsync(new HomeInventory.Application.Notifications.ListNotificationsQuery(), cancellation_token);
    }

    /// <summary>
    /// Préstamos sin devolver con nombre de artículo y contacto, y la ruta del
    /// espacio del que salieron. <paramref name="item_ids"/> nulo trae todos.
    /// </summary>
    private async Task<List<AssistantLoanInfo>> LoadOpenLoansAsync(
        AppDbContext db_context,
        IReadOnlyCollection<Guid>? item_ids,
        IReadOnlyDictionary<Guid, Space> spaces,
        CancellationToken cancellation_token)
    {
        var query = db_context.Loans
            .AsNoTracking()
            .Where(loan => loan.Status != LoanStatus.Returned);
        if (item_ids is not null)
        {
            query = query.Where(loan => item_ids.Contains(loan.ItemId));
        }

        var loans = await query.ToListAsync(cancellation_token);
        if (loans.Count == 0)
        {
            return [];
        }

        var loan_item_ids = loans.Select(loan => loan.ItemId).Distinct().ToList();
        var items = await db_context.Items
            .AsNoTracking()
            .Where(item => loan_item_ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellation_token);
        var contact_ids = loans.Select(loan => loan.ContactId).Distinct().ToList();
        var contacts = await db_context.Contacts
            .AsNoTracking()
            .Where(contact => contact_ids.Contains(contact.Id))
            .ToDictionaryAsync(contact => contact.Id, cancellation_token);
        var lot_ids = loans.Select(loan => loan.LotId).Distinct().ToList();
        var lot_spaces = await db_context.StockLots
            .AsNoTracking()
            .Where(lot => lot_ids.Contains(lot.Id))
            .ToDictionaryAsync(lot => lot.Id, lot => lot.SpaceId, cancellation_token);
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        return loans
            .Where(loan => items.ContainsKey(loan.ItemId))
            .Select(loan =>
            {
                var item = items[loan.ItemId];
                Guid? origin_id = lot_spaces.TryGetValue(loan.LotId, out var space_id)
                    && spaces.ContainsKey(space_id)
                    ? space_id
                    : null;
                return new AssistantLoanInfo(
                    loan.Id,
                    item.Id,
                    item.Name,
                    item.Unit,
                    contacts.TryGetValue(loan.ContactId, out var contact) ? contact.Name : "(sin contacto)",
                    loan.Quantity,
                    loan.ExpectedReturnDate,
                    loan.IsOverdue(today),
                    origin_id,
                    origin_id is { } id ? BuildSpacePath(id, spaces) : string.Empty);
            })
            .OrderBy(loan => loan.ExpectedReturnDate)
            .ThenBy(loan => loan.ItemName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static IReadOnlyDictionary<string, string>? MergeExtraData(
        IReadOnlyDictionary<string, string>? existing,
        IReadOnlyDictionary<string, string>? updated)
    {
        if (updated is null || updated.Count == 0)
        {
            return existing;
        }

        var merged = existing is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(existing, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in updated)
        {
            merged[pair.Key] = pair.Value;
        }

        return merged;
    }

    private static bool IsFoodCategory(string category_name)
    {
        var normalized = NormalizeComparison(category_name);
        if (non_food_category_keywords.Any(keyword =>
            normalized.Contains(keyword, StringComparison.Ordinal)))
        {
            return false;
        }

        return food_category_keywords.Any(keyword =>
            normalized.Contains(keyword, StringComparison.Ordinal));
    }

    private static List<Space> GetDestinationCandidates(
        IReadOnlyDictionary<Guid, Space> spaces,
        bool include_non_leaf_fallback)
    {
        var leaf_ids = GetLeafIds(spaces);
        return spaces.Values
            .Where(space => space.Type != SpaceType.Home
                && (include_non_leaf_fallback || leaf_ids.Contains(space.Id)))
            .ToList();
    }

    private static HashSet<Guid> GetLeafIds(IReadOnlyDictionary<Guid, Space> spaces)
    {
        var parent_ids = spaces.Values
            .Where(space => space.ParentId.HasValue)
            .Select(space => space.ParentId!.Value)
            .ToHashSet();

        return spaces.Values
            .Where(space => !parent_ids.Contains(space.Id))
            .Select(space => space.Id)
            .ToHashSet();
    }

    private static string BuildSpacePath(
        Guid space_id,
        IReadOnlyDictionary<Guid, Space> spaces)
    {
        if (!spaces.TryGetValue(space_id, out var current))
        {
            return string.Empty;
        }

        var parts = new List<string>();
        var visited = new HashSet<Guid>();
        Space? space = current;
        while (space is not null && visited.Add(space.Id))
        {
            parts.Add(space.Name);
            space = space.ParentId.HasValue && spaces.TryGetValue(space.ParentId.Value, out var parent)
                ? parent
                : null;
        }

        parts.Reverse();
        return string.Join(" › ", parts);
    }

    private static string SanitizeFtsQuery(string query)
    {
        var builder = new StringBuilder(query.Length);
        var previous_was_space = true;
        foreach (var character in query)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
                previous_was_space = false;
            }
            else if (!previous_was_space)
            {
                builder.Append(' ');
                previous_was_space = true;
            }
        }

        return builder.ToString().Trim();
    }

    private static string NormalizeComparison(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
