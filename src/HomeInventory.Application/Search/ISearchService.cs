namespace HomeInventory.Application.Search;

public sealed record SearchResultItem(Guid ItemId, string Name, double Rank);

public interface ISearchService
{
    Task<IReadOnlyList<SearchResultItem>> SearchAsync(
        string search_text,
        int limit,
        CancellationToken cancellation_token);
}
