using HomeInventory.Application.Common;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Items;

public sealed record CreateItemCommand(
    Guid CategoryId,
    string Name,
    string Description,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    Guid FirstSpaceId,
    decimal FirstQuantity,
    DateOnly? ExpiryDate = null,
    string? Barcode = null,
    string? Brand = null,
    IReadOnlyDictionary<string, string>? ExtraData = null);

public sealed class CreateItemHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public CreateItemHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<Guid>> HandleAsync(
        CreateItemCommand command,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return Result<Guid>.Failure(new Error("Item.NameRequired", "El nombre del artículo es obligatorio.", ErrorType.Validation));
        }

        var category = await _db_context.Categories
            .FirstOrDefaultAsync(c => c.Id == command.CategoryId, cancellation_token);

        if (category is null)
        {
            return Result<Guid>.Failure(ItemErrors.CategoryNotFound);
        }

        var first_space = await _db_context.Spaces
            .FirstOrDefaultAsync(s => s.Id == command.FirstSpaceId, cancellation_token);

        if (first_space is null)
        {
            return Result<Guid>.Failure(ItemErrors.FirstSpaceNotFound);
        }

        var creation_result = Item.Create(
            _current_user.HouseholdId,
            command.CategoryId,
            command.Name,
            command.Description,
            command.Unit,
            command.MinimumStock,
            command.FirstSpaceId,
            command.FirstQuantity,
            command.ExpiryDate,
            command.Barcode,
            command.Brand,
            command.ExtraData);

        if (!creation_result.IsSuccess)
        {
            return Result<Guid>.Failure(new Error(creation_result.Error!.Code, creation_result.Error.Message, ErrorType.Validation));
        }

        var item_creation = creation_result.Value!;
        await _db_context.Items.AddAsync(item_creation.Item, cancellation_token);
        await _db_context.StockLots.AddAsync(item_creation.FirstLot, cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result<Guid>.Success(item_creation.Item.Id);
    }
}
