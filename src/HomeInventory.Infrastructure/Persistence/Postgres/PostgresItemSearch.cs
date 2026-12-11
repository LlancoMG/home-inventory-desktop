using System.Data;
using System.Data.Common;
using HomeInventory.Application.Search;
using HomeInventory.Domain.Items;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Infrastructure.Persistence;

/// <summary>
/// Búsqueda de texto completo en PostgreSQL con el mismo comportamiento que
/// FTS5 en la base local: sin distinguir tildes ni mayúsculas, con prefijo en
/// cada palabra y todas las palabras obligatorias.
/// </summary>
public static class PostgresItemSearch
{
    public static async Task IndexAsync(
        AppDbContext db_context,
        Item item,
        string category_name,
        string location_path,
        CancellationToken cancellation_token)
    {
        var document_text = string.Join(
            ' ',
            item.Name,
            item.Description,
            category_name,
            item.Brand ?? string.Empty,
            string.Join(' ', item.Tags),
            item.Notes ?? string.Empty,
            location_path);

        await using var command = db_context.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            INSERT INTO items_search (item_id, household_id, name, document)
            VALUES (@item_id, @household_id, @name, to_tsvector('simple', unaccent(lower(@document))))
            ON CONFLICT (household_id, item_id)
            DO UPDATE SET name = EXCLUDED.name, document = EXCLUDED.document;
            """;
        AddParameter(command, "@item_id", item.Id);
        AddParameter(command, "@household_id", item.HouseholdId);
        AddParameter(command, "@name", item.Name);
        AddParameter(command, "@document", document_text);
        await command.ExecuteNonQueryAsync(cancellation_token);
    }

    public static async Task<IReadOnlyList<SearchResultItem>> SearchAsync(
        AppDbContext db_context,
        string search_text,
        int limit,
        CancellationToken cancellation_token)
    {
        var query = BuildPrefixQuery(search_text);
        if (query.Length == 0 || limit <= 0)
        {
            return [];
        }

        await using var command = db_context.Database.GetDbConnection().CreateCommand();
        // El rango se devuelve negativo para que, como con bm25 de FTS5, un valor
        // menor signifique un resultado más relevante.
        command.CommandText = """
            SELECT item_id, name, -ts_rank(document, to_tsquery('simple', unaccent(@query)))
            FROM items_search
            WHERE household_id = @household_id
              AND document @@ to_tsquery('simple', unaccent(@query))
            ORDER BY 3
            LIMIT @limit;
            """;
        AddParameter(command, "@query", query);
        AddParameter(command, "@household_id", db_context.HouseholdId);
        AddParameter(command, "@limit", limit);

        var results = new List<SearchResultItem>();
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellation_token);
        while (await reader.ReadAsync(cancellation_token))
        {
            results.Add(new SearchResultItem(reader.GetGuid(0), reader.GetString(1), Convert.ToDouble(reader.GetValue(2), System.Globalization.CultureInfo.InvariantCulture)));
        }

        return results;
    }

    /// <summary>
    /// Convierte el texto del usuario en una consulta <c>tsquery</c> segura:
    /// solo letras y dígitos, cada palabra con prefijo y todas unidas con «y».
    /// </summary>
    public static string BuildPrefixQuery(string? search_text)
    {
        if (string.IsNullOrWhiteSpace(search_text))
        {
            return string.Empty;
        }

        var words = search_text
            .ToLowerInvariant()
            .Split(static character => !char.IsLetterOrDigit(character))
            .Where(word => word.Length > 0)
            .Select(word => word + ":*");
        return string.Join(" & ", words);
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}

file static class StringSplitExtensions
{
    public static IEnumerable<string> Split(this string text, Func<char, bool> is_separator)
    {
        var start = 0;
        for (var index = 0; index <= text.Length; index++)
        {
            if (index == text.Length || is_separator(text[index]))
            {
                if (index > start)
                {
                    yield return text[start..index];
                }

                start = index + 1;
            }
        }
    }
}
