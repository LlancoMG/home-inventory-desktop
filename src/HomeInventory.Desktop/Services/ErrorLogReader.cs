using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace HomeInventory.Desktop.Services;

/// <summary>Una entrada del registro: cabecera más las líneas de detalle que la siguen.</summary>
public sealed record ErrorLogEntry(
    DateTimeOffset Timestamp,
    string Level,
    string Source,
    string Message,
    string Details)
{
    public bool IsError => Level is "ERR" or "FTL";

    public string LevelLabel => Level switch
    {
        "FTL" => "Grave",
        "ERR" => "Error",
        "WRN" => "Aviso",
        "INF" => "Información",
        _ => Level
    };

    /// <summary>Texto completo para copiar y compartir (ya sin secretos).</summary>
    public string FullText => Details.Length == 0
        ? $"{Timestamp:yyyy-MM-dd HH:mm:ss} [{Level}] [{Source}] {Message}"
        : $"{Timestamp:yyyy-MM-dd HH:mm:ss} [{Level}] [{Source}] {Message}{Environment.NewLine}{Details}";
}

/// <summary>
/// Lee los archivos de <see cref="AppLog"/> para la pantalla «Registro de
/// errores». Abre los archivos compartidos, así funciona mientras la app
/// sigue escribiendo, y devuelve las entradas más nuevas primero.
/// </summary>
public static partial class ErrorLogReader
{
    public const int default_maximum_entries = 300;

    public static IReadOnlyList<ErrorLogEntry> ReadRecent(
        string logs_directory,
        int maximum_entries = default_maximum_entries)
    {
        if (string.IsNullOrWhiteSpace(logs_directory) || !Directory.Exists(logs_directory) || maximum_entries <= 0)
        {
            return [];
        }

        var files = new DirectoryInfo(logs_directory)
            .GetFiles($"{AppLog.file_prefix}*.log")
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ThenByDescending(file => file.Name, StringComparer.Ordinal);
        var entries = new List<ErrorLogEntry>();
        foreach (var file in files)
        {
            entries.AddRange(Parse(ReadAllLines(file.FullName)).Reverse());
            if (entries.Count >= maximum_entries)
            {
                break;
            }
        }

        return entries
            .OrderByDescending(entry => entry.Timestamp)
            .Take(maximum_entries)
            .ToList();
    }

    /// <summary>Agrupa las líneas en entradas, en el orden del archivo.</summary>
    public static IReadOnlyList<ErrorLogEntry> Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var entries = new List<ErrorLogEntry>();
        ErrorLogEntry? current = null;
        var details = new StringBuilder();

        void Flush()
        {
            if (current is not null)
            {
                entries.Add(current with { Details = details.ToString().TrimEnd() });
            }

            details.Clear();
        }

        foreach (var line in lines)
        {
            var match = HeaderPattern().Match(line);
            if (match.Success
                && DateTimeOffset.TryParse(
                    match.Groups["timestamp"].Value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var timestamp))
            {
                Flush();
                current = new ErrorLogEntry(
                    timestamp,
                    match.Groups["level"].Value,
                    match.Groups["source"].Value,
                    match.Groups["message"].Value.Trim(),
                    string.Empty);
                continue;
            }

            if (current is not null && line.Length > 0)
            {
                details.AppendLine(line);
            }
        }

        Flush();
        return entries;
    }

    private static List<string> ReadAllLines(string path)
    {
        var lines = new List<string>();
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                lines.Add(line);
            }
        }
        catch (IOException)
        {
            // Un archivo que se está rotando o borrando se salta; el resto se muestra.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return lines;
    }

    [GeneratedRegex(@"^(?<timestamp>\d{4}-\d{2}-\d{2}T\S+) \[(?<level>[A-Z]{3})\] \[(?<source>[^\]]*)\] ?(?<message>.*)$")]
    private static partial Regex HeaderPattern();
}
