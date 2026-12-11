using System.Data;
using HomeInventory.Application.Common;
using HomeInventory.Application.Search;
using HomeInventory.Domain.Items;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Infrastructure.Persistence;

public sealed record FtsSearchResult(Guid ItemId, string Name, double Rank);

public sealed class Fts5SearchService : ISearchService
{
    private readonly AppDbContext? _db_context;

    public Fts5SearchService()
    {
    }

    public Fts5SearchService(AppDbContext db_context)
    {
        _db_context = db_context;
    }

    public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
        string search_text,
        int limit,
        CancellationToken cancellation_token = default)
    {
        if (_db_context is null)
        {
            throw new InvalidOperationException("AppDbContext no fue proporcionado a Fts5SearchService.");
        }

        return SearchAsync(_db_context, search_text, limit, cancellation_token);
    }

    public async Task EnsureCreatedAsync(AppDbContext db_context, CancellationToken cancellation_token)
    {
        await db_context.Database.OpenConnectionAsync(cancellation_token);
        if (db_context.IsPostgres)
        {
            // En PostgreSQL la tabla la crea la migración AddCloudSupportTables.
            return;
        }

        await using var command = db_context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "CREATE VIRTUAL TABLE IF NOT EXISTS items_search USING fts5(item_id UNINDEXED, household_id UNINDEXED, name, description, brand, tags, notes, location_path, tokenize='unicode61 remove_diacritics 2');";
        await command.ExecuteNonQueryAsync(cancellation_token);
    }

    public async Task IndexItemAsync(
        AppDbContext db_context,
        Item item,
        string category_name,
        string location_path,
        CancellationToken cancellation_token)
    {
        await EnsureCreatedAsync(db_context, cancellation_token);
        if (db_context.IsPostgres)
        {
            await PostgresItemSearch.IndexAsync(db_context, item, category_name, location_path, cancellation_token);
            return;
        }

        var connection = db_context.Database.GetDbConnection();
        await using var transaction = await connection.BeginTransactionAsync(cancellation_token);
        await ExecuteAsync(
            connection,
            transaction,
            "DELETE FROM items_search WHERE item_id = $item_id AND household_id = $household_id;",
            new Dictionary<string, object>
            {
                ["$item_id"] = item.Id.ToString(),
                ["$household_id"] = item.HouseholdId.ToString()
            },
            cancellation_token);
        await ExecuteAsync(
            connection,
            transaction,
            "INSERT INTO items_search(item_id, household_id, name, description, brand, tags, notes, location_path) VALUES ($item_id, $household_id, $name, $description, $brand, $tags, $notes, $location_path);",
            new Dictionary<string, object>
            {
                ["$item_id"] = item.Id.ToString(),
                ["$household_id"] = item.HouseholdId.ToString(),
                ["$name"] = item.Name,
                ["$description"] = $"{item.Description} {category_name}",
                ["$brand"] = item.Brand ?? string.Empty,
                ["$tags"] = string.Join(' ', item.Tags),
                ["$notes"] = item.Notes,
                ["$location_path"] = location_path
            },
            cancellation_token);
        await transaction.CommitAsync(cancellation_token);
    }

    public async Task<IReadOnlyList<SearchResultItem>> SearchAsync(
        AppDbContext db_context,
        string search_text,
        int limit,
        CancellationToken cancellation_token)
    {
        if (string.IsNullOrWhiteSpace(search_text) || limit <= 0)
        {
            return [];
        }

        await EnsureCreatedAsync(db_context, cancellation_token);
        if (db_context.IsPostgres)
        {
            return await PostgresItemSearch.SearchAsync(db_context, search_text, limit, cancellation_token);
        }

        await using var command = db_context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT item_id, name, bm25(items_search) FROM items_search WHERE items_search MATCH $query AND household_id = $household_id ORDER BY bm25(items_search) LIMIT $limit;";
        AddParameter(command, "$query", $"{search_text.Trim()}*");
        AddParameter(command, "$household_id", db_context.HouseholdId.ToString());
        AddParameter(command, "$limit", limit);
        var results = new List<SearchResultItem>();
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellation_token);
        while (await reader.ReadAsync(cancellation_token))
        {
            results.Add(new SearchResultItem(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetDouble(2)));
        }

        return results;
    }

    private static async Task ExecuteAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        string sql,
        IReadOnlyDictionary<string, object> values,
        CancellationToken cancellation_token)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var value in values)
        {
            AddParameter(command, value.Key, value.Value);
        }

        await command.ExecuteNonQueryAsync(cancellation_token);
    }

    private static void AddParameter(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
