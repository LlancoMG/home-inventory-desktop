using System.Text;
using System.Text.Json;
using HomeInventory.Application.Assistant;

namespace HomeInventory.Infrastructure.Assistant;

/// <summary>
/// Auditoría local en JSON Lines. Cada línea registra acción, resultado,
/// duración e identificadores; nunca el texto del mensaje, la foto ni secretos.
/// Si el archivo supera 2 MB se rota a <c>.1</c> para no crecer sin límite.
/// </summary>
public sealed class FileAssistantAuditLog : IAssistantAuditLog
{
    public const string file_name = "assistant.audit.jsonl";
    public const long maximum_file_bytes = 2 * 1024 * 1024;

    private static readonly JsonSerializerOptions json_options =
        new(JsonSerializerDefaults.Web);

    private static readonly Encoding append_encoding =
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly string _file_path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileAssistantAuditLog(string data_directory)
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

    public async Task WriteAsync(
        AssistantAuditEntry entry,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        await _gate.WaitAsync(cancellation_token);
        try
        {
            var directory = Path.GetDirectoryName(_file_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            RotateIfNeeded();
            var line = JsonSerializer.Serialize(entry, json_options);
            await File.AppendAllTextAsync(
                _file_path,
                line + Environment.NewLine,
                append_encoding,
                cancellation_token);
        }
        catch (IOException)
        {
            // La auditoría es best-effort: un disco lleno no debe tumbar el bot.
        }
        catch (UnauthorizedAccessException)
        {
        }
        finally
        {
            _gate.Release();
        }
    }

    private void RotateIfNeeded()
    {
        if (!File.Exists(_file_path))
        {
            return;
        }

        var info = new FileInfo(_file_path);
        if (info.Length < maximum_file_bytes)
        {
            return;
        }

        File.Move(_file_path, _file_path + ".1", overwrite: true);
    }
}
