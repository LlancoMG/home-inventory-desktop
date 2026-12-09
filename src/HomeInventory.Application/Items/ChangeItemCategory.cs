using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Items;

public sealed record ChangeItemCategoryCommand(
    Guid ItemId,
    Guid CategoryId);

/// <summary>
/// Cambia solo la categoría de un artículo, sin exigir que el cliente envíe el
/// resto de los campos. Se usa desde el asistente después de crear un artículo
/// por texto.
/// </summary>
public sealed class ChangeItemCategoryHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public ChangeItemCategoryHandler(
        IAppDbContext db_context,
        IClock clock)
    {
        _db_context = db_context ?? throw new ArgumentNullException(nameof(db_context));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<Result> HandleAsync(
        ChangeItemCategoryCommand command,
        CancellationToken cancellation_token = default)
    {
        if (command.ItemId == Guid.Empty || command.CategoryId == Guid.Empty)
        {
            return Result.Failure(new Error(
                "Item.InvalidOwner",
                "El artículo y la categoría son obligatorios.",
                ErrorType.Validation));
        }

        var item = await _db_context.Items
            .FirstOrDefaultAsync(
                candidate => candidate.Id == command.ItemId,
                cancellation_token);
        if (item is null)
        {
            return Result.Failure(ItemErrors.NotFound);
        }

        var category_exists = await _db_context.Categories
            .AnyAsync(
                candidate => candidate.Id == command.CategoryId,
                cancellation_token);
        if (!category_exists)
        {
            return Result.Failure(ItemErrors.CategoryNotFound);
        }

        var change_result = item.ChangeCategory(
            command.CategoryId,
            _clock.UtcNow);
        if (!change_result.IsSuccess)
        {
            return Result.Failure(new Error(
                change_result.Error!.Code,
                change_result.Error.Message,
                ErrorType.Validation));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }
}
