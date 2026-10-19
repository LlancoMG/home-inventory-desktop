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
    IReadOnlyDictionary<string, string>? ExtraData = null);

public sealed class UpdateItemHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public UpdateItemHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        UpdateItemCommand command,
        CancellationToken cancellation_token = default)
    {
        var item = await _db_context.Items
            .FirstOrDefaultAsync(i => i.Id == command.ItemId, cancellation_token);

        if (item is null)
        {
            return Result.Failure(ItemErrors.NotFound);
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
            return Result.Failure(new Error(update_result.Error!.Code, update_result.Error.Message, ErrorType.Validation));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }
}
