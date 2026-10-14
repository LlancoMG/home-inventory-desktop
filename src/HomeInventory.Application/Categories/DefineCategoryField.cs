using HomeInventory.Application.Common;
using HomeInventory.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Categories;

public sealed record DefineCategoryFieldCommand(
    Guid CategoryId,
    string Key,
    string Label,
    CategoryFieldDataType DataType,
    bool IsRequired = false,
    IReadOnlyList<string>? Options = null,
    int SortOrder = 0);

public sealed class DefineCategoryFieldHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;

    public DefineCategoryFieldHandler(IAppDbContext db_context, ICurrentUser current_user)
    {
        _db_context = db_context;
        _current_user = current_user;
    }

    public async Task<Result<Guid>> HandleAsync(
        DefineCategoryFieldCommand command,
        CancellationToken cancellation_token = default)
    {
        var category = await _db_context.Categories
            .FirstOrDefaultAsync(c => c.Id == command.CategoryId, cancellation_token);

        if (category is null)
        {
            return Result<Guid>.Failure(CategoryErrors.NotFound);
        }

        if (string.IsNullOrWhiteSpace(command.Key))
        {
            return Result<Guid>.Failure(CategoryErrors.KeyRequired);
        }

        if (string.IsNullOrWhiteSpace(command.Label))
        {
            return Result<Guid>.Failure(CategoryErrors.LabelRequired);
        }

        var normalized_key = command.Key.Trim();

        var key_exists = await _db_context.CategoryFields
            .AnyAsync(f => f.CategoryId == command.CategoryId && f.Key.ToLower() == normalized_key.ToLower(), cancellation_token);

        if (key_exists)
        {
            return Result<Guid>.Failure(CategoryErrors.DuplicateKey);
        }

        var field_result = CategoryField.Create(
            _current_user.HouseholdId,
            command.CategoryId,
            normalized_key,
            command.Label.Trim(),
            command.DataType,
            command.IsRequired,
            command.Options,
            command.SortOrder);

        if (!field_result.IsSuccess)
        {
            return Result<Guid>.Failure(new Error(field_result.Error!.Code, field_result.Error.Message, ErrorType.Validation));
        }

        var field = field_result.Value!;
        await _db_context.CategoryFields.AddAsync(field, cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result<Guid>.Success(field.Id);
    }
}
