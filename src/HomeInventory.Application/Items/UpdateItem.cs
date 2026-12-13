using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Items;

public sealed record UpdateItemCommand(
    Guid ItemId,
    string Name,
    string Description,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    string? Barcode = null,
    string? Brand = null,
    int? ExpiryAlertDaysOverride = null,
    decimal? PurchasePrice = null,
    DateOnly? PurchaseDate = null,
    DateOnly? WarrantyUntil = null,
    string? SerialNumber = null,
    IReadOnlyList<string>? Tags = null,
    string? Notes = null,
    IReadOnlyDictionary<string, string>? ExtraData = null,
    long? ExpectedVersion = null,
    Guid? CategoryId = null);

public sealed class UpdateItemHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public UpdateItemHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result<long>> HandleAsync(
        UpdateItemCommand command,
        CancellationToken cancellation_token = default)
    {
        var item = await _db_context.Items
            .FirstOrDefaultAsync(i => i.Id == command.ItemId, cancellation_token);

        if (item is null)
        {
            return Result<long>.Failure(ItemErrors.NotFound);
        }

        if (command.ExpectedVersion is long expected_version &&
            expected_version != item.Version)
        {
            return Result<long>.Failure(ConcurrencyErrors.VersionMismatch);
        }

        // Cambiar la categoría junto con el resto: los datos extra que manda el
        // cliente ya son solo los de la nueva categoría (T-12.11).
        if (command.CategoryId is Guid category_id && category_id != item.CategoryId)
        {
            var category_exists = await _db_context.Categories
                .AnyAsync(candidate => candidate.Id == category_id, cancellation_token);
            if (!category_exists)
            {
                return Result<long>.Failure(ItemErrors.CategoryNotFound);
            }

            var category_result = item.ChangeCategory(category_id, _clock.UtcNow);
            if (!category_result.IsSuccess)
            {
                return Result<long>.Failure(new Error(category_result.Error!.Code, category_result.Error.Message, ErrorType.Validation));
            }
        }

        var update_result = item.Update(
            command.Name,
            command.Description,
            command.Unit,
            command.MinimumStock,
            command.Barcode,
            command.Brand,
            command.ExpiryAlertDaysOverride,
            command.PurchasePrice,
            command.PurchaseDate,
            command.WarrantyUntil,
            command.SerialNumber,
            command.Tags ?? item.Tags,
            command.Notes ?? item.Notes,
            command.ExtraData ?? item.ExtraData,
            _clock.UtcNow);

        if (!update_result.IsSuccess)
        {
            return Result<long>.Failure(new Error(update_result.Error!.Code, update_result.Error.Message, ErrorType.Validation));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<long>.Success(item.Version);
    }
}
