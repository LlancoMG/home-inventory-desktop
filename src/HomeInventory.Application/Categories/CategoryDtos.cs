using HomeInventory.Domain.Catalog;

namespace HomeInventory.Application.Categories;

public sealed record CategoryFieldDto(
    Guid Id,
    Guid CategoryId,
    string Key,
    string Label,
    CategoryFieldDataType DataType,
    bool IsRequired,
    IReadOnlyList<string> Options,
    int SortOrder);

public sealed record CategoryDto(
    Guid Id,
    string Name,
    string Icon,
    string Color,
    bool IsSystem,
    int? ExpiryAlertDays,
    IReadOnlyList<CategoryFieldDto> Fields);
