using HomeInventory.Application.Common;
using HomeInventory.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Categories;

public sealed record CreateCategoryCommand(
    string Name,
    string Icon = "box",
    string Color = "#4F8CFF",
    int? ExpiryAlertDays = 14);

public sealed class CreateCategoryHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;

    public CreateCategoryHandler(IAppDbContext db_context, ICurrentUser current_user)
    {
        _db_context = db_context;
        _current_user = current_user;
    }

    public async Task<Result<Guid>> HandleAsync(
        CreateCategoryCommand command,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return Result<Guid>.Failure(CategoryErrors.NameRequired);
        }

        var normalized_name = command.Name.Trim();

        var exists = await _db_context.Categories
            .AnyAsync(c => c.Name.ToLower() == normalized_name.ToLower(), cancellation_token);

        if (exists)
        {
            return Result<Guid>.Failure(CategoryErrors.NameAlreadyExists);
        }

        var category_result = Category.Create(
            _current_user.HouseholdId,
            normalized_name,
            string.IsNullOrWhiteSpace(command.Icon) ? "box" : command.Icon.Trim(),
            string.IsNullOrWhiteSpace(command.Color) ? "#4F8CFF" : command.Color.Trim(),
            is_system: false,
            command.ExpiryAlertDays);

        if (!category_result.IsSuccess)
        {
            return Result<Guid>.Failure(new Error(category_result.Error!.Code, category_result.Error.Message, ErrorType.Validation));
        }

        var category = category_result.Value!;
        await _db_context.Categories.AddAsync(category, cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result<Guid>.Success(category.Id);
    }
}
