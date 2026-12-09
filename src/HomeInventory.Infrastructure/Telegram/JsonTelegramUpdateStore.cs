using System.Text.Json;
using System.Text.Json.Serialization;

namespace HomeInventory.Infrastructure.Telegram;

/// <summary>
/// Guarda el último <c>update_id</c> en un JSON pequeño dentro del directorio de
/// datos. La escritura usa un archivo temporal para no dejar el estado a medias.
/// </summary>
public sealed class JsonTelegramUpdateStore : ITelegramUpdateStore
{
    public const string file_name = "telegram.lastsync.json";

    private static readonly JsonSerializerOptions json_options =
        new(JsonSerializerDefaults.Web);

    private readonly string _file_path;

    public JsonTelegramUpdateStore(string file_path)
    {
        if (string.IsNullOrWhiteSpace(file_path))
        {
            throw new ArgumentException(
                "La ruta del archivo de sincronización es obligatoria.",
                nameof(file_path));
        }

        _file_path = Path.GetFullPath(file_path);
    }

    public string FilePath => _file_path;

    public async Task<long?> GetLastUpdateIdAsync(
        CancellationToken cancellation_token = default)
    {
        if (!File.Exists(_file_path))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(_file_path);
            var state = await JsonSerializer.DeserializeAsync<TelegramSyncState>(
                stream,
                json_options,
                cancellation_token);
            return state?.LastUpdateId is > 0 ? state.LastUpdateId : null;
        }
        catch (JsonException)
        {
            // Un archivo corrupto equivale a no tener estado; se vuelve a crear
            // en el siguiente guardado.
            return null;
        }
    }

    public async Task SaveLastUpdateIdAsync(
        long update_id,
        CancellationToken cancellation_token = default)
    {
        var directory = Path.GetDirectoryName(_file_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary_path = _file_path + ".tmp";
        await using (var stream = File.Create(temporary_path))
        {
            await JsonSerializer.SerializeAsync(
                stream,
                new TelegramSyncState(update_id),
                json_options,
                cancellation_token);
        }

        File.Move(temporary_path, _file_path, overwrite: true);
    }

    private sealed record TelegramSyncState(
        [property: JsonPropertyName("lastUpdateId")] long LastUpdateId);
}
