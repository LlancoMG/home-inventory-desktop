using HomeInventory.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Categories;

public sealed record ListCategoriesQuery(bool IncludeFields = true);

public sealed class ListCategoriesHandler
{
    private readonly IAppDbContext _db_context;

    public ListCategoriesHandler(IAppDbContext db_context)
    {
        _db_context = db_context;
    }

    public async Task<Result<IReadOnlyList<CategoryDto>>> HandleAsync(
        ListCategoriesQuery query,
        CancellationToken cancellation_token = default)
    {
        var categories = await _db_context.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync(cancellation_token);

        ILookup<Guid, CategoryFieldDto> fields_by_category;
        if (query.IncludeFields)
        {
            var fields = await _db_context.CategoryFields
                .AsNoTracking()
                .OrderBy(f => f.SortOrder)
                .ThenBy(f => f.Label)
                .Select(f => new CategoryFieldDto(
                    f.Id,
                    f.CategoryId,
                    f.Key,
                    f.Label,
                    f.DataType,
                    f.IsRequired,
                    f.Options,
                    f.SortOrder))
                .ToListAsync(cancellation_token);

            fields_by_category = fields.ToLookup(f => f.CategoryId);
        }
        else
        {
            fields_by_category = Array.Empty<CategoryFieldDto>().ToLookup(f => f.CategoryId);
        }

        var result = categories
            .Select(c => new CategoryDto(
                c.Id,
                c.Name,
                c.Icon,
                c.Color,
                c.IsSystem,
                c.ExpiryAlertDays,
                fields_by_category[c.Id].ToList()))
            .ToList();

        return Result<IReadOnlyList<CategoryDto>>.Success(result);
    }
}
