using HomeInventory.Application.Common;
using HomeInventory.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Categories;

public sealed record UpdateCategoryCommand(
    Guid CategoryId,
    string Name,
    string Icon = "box",
    string Color = "#4F8CFF",
    int? ExpiryAlertDays = null);

public sealed class UpdateCategoryHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public UpdateCategoryHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(
        UpdateCategoryCommand command,
        CancellationToken cancellation_token = default)
    {
        var category = await _db_context.Categories
            .FirstOrDefaultAsync(c => c.Id == command.CategoryId, cancellation_token);

        if (category is null)
        {
            return Result.Failure(CategoryErrors.NotFound);
        }

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return Result.Failure(CategoryErrors.NameRequired);
        }

        var normalized_name = command.Name.Trim();

        if (!string.Equals(category.Name, normalized_name, StringComparison.OrdinalIgnoreCase))
        {
            var exists = await _db_context.Categories
                .AnyAsync(c => c.Id != command.CategoryId && c.Name.ToLower() == normalized_name.ToLower(), cancellation_token);

            if (exists)
            {
                return Result.Failure(CategoryErrors.NameAlreadyExists);
            }
        }

        var update_result = category.Update(
            normalized_name,
            command.Icon,
            command.Color,
            command.ExpiryAlertDays,
            _clock.UtcNow);

        if (!update_result.IsSuccess)
        {
            return Result.Failure(new Error(update_result.Error!.Code, update_result.Error.Message, ErrorType.Validation));
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result.Success();
    }
}
