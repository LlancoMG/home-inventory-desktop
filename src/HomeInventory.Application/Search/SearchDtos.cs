using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Search;

public sealed record SearchResultDto(
    Guid ItemId,
    string Name,
    string CategoryName,
    string LocationPath,
    decimal TotalQuantity,
    UnitOfMeasure Unit);

public sealed record SearchResultsDto(
    IReadOnlyList<SearchResultDto> Results,
    int TotalCount);
