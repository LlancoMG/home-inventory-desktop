using System.Text.Json;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Infrastructure.Assistant;

/// <summary>
/// Persiste la lista blanca y las preferencias del asistente en un JSON pequeño
/// dentro del directorio de datos. No guarda secretos; esos viven en DPAPI.
/// </summary>
public sealed class JsonAssistantAccessStore : IAssistantAccessStore
{
    public const string file_name = "assistant.settings.json";

    private static readonly JsonSerializerOptions json_options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _file_path;

    public JsonAssistantAccessStore(string data_directory)
    {
        if (string.IsNullOrWhiteSpace(data_directory))
        {
            throw new ArgumentException(
                "El directorio de datos es obligatorio.",
                nameof(data_directory));
        }

        _file_path = Path.Combine(Path.GetFullPath(data_directory), file_name);
    }

    public string FilePath => _file_path;

    public async Task<AssistantAccessSettings> LoadAsync(
        CancellationToken cancellation_token = default)
    {
        if (!File.Exists(_file_path))
        {
            return AssistantAccessSettings.Default;
        }

        try
        {
            var info = new FileInfo(_file_path);
            if (info.Length is 0 or > 1024 * 1024)
            {
                return AssistantAccessSettings.Default;
            }

            await using var stream = File.OpenRead(_file_path);
            var settings = await JsonSerializer.DeserializeAsync<AssistantAccessSettings>(
                stream,
                json_options,
                cancellation_token);
            return Normalize(settings);
        }
        catch (JsonException)
        {
            return AssistantAccessSettings.Default;
        }
        catch (IOException)
        {
            return AssistantAccessSettings.Default;
        }
        catch (UnauthorizedAccessException)
        {
            return AssistantAccessSettings.Default;
        }
    }

    public async Task<Result> SaveAsync(
        AssistantAccessSettings settings,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        try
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
                    Normalize(settings),
                    json_options,
                    cancellation_token);
            }

            File.Move(temporary_path, _file_path, overwrite: true);
            return Result.Success();
        }
        catch (JsonException)
        {
            return Result.Failure(AssistantErrors.SettingsUnavailable);
        }
        catch (IOException)
        {
            return Result.Failure(AssistantErrors.SettingsUnavailable);
        }
        catch (UnauthorizedAccessException)
        {
            return Result.Failure(AssistantErrors.SettingsUnavailable);
        }
    }

    private static AssistantAccessSettings Normalize(AssistantAccessSettings? settings)
    {
        if (settings is null)
        {
            return AssistantAccessSettings.Default;
        }

        var model = string.IsNullOrWhiteSpace(settings.Model)
            ? AssistantAccessSettings.default_model
            : settings.Model.Trim();
        if (model.Length > AssistantAccessSettings.maximum_model_length ||
            model.Any(character =>
                !char.IsAsciiLetterOrDigit(character) &&
                character is not ('.' or '-' or '_')))
        {
            model = AssistantAccessSettings.default_model;
        }

        var chats = (settings.Chats ?? [])
            .Where(chat =>
                chat.ChatId != 0 &&
                chat.UserId > 0 &&
                chat.LinkedUserId != Guid.Empty)
            .GroupBy(chat => chat.ChatId)
            .Select(group => group.OrderByDescending(chat => chat.AddedAt).First())
            .OrderBy(chat => chat.AddedAt)
            .ToArray();

        return new AssistantAccessSettings(
            settings.Enabled,
            settings.AllowGroups,
            model,
            chats);
    }
}
