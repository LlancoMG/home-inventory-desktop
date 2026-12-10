using System.IO;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Registro local de la app con Serilog (T-12.02): un archivo por día en la
/// carpeta <c>logs</c> de los datos, con tope de tamaño y 14 días de historia.
/// Todo texto pasa por <see cref="LogRedactor"/>: nunca se registran tokens,
/// claves ni contraseñas. Sin configurar, no escribe nada.
/// </summary>
public static class AppLog
{
    public const string file_prefix = "inventario-";
    public const string logs_folder_name = "logs";
    public const int retained_days = 14;
    public const long file_size_limit_bytes = 10 * 1024 * 1024;

    // El visor de errores separa cada entrada por esta cabecera.
    public const string output_template =
        "{Timestamp:o} [{Level:u3}] [{Source:l}] {Text:l}{NewLine}";

    private static Logger? _logger;

    /// <summary>Carpeta de los registros, o <c>null</c> si todavía no se configuró.</summary>
    public static string? LogsDirectory { get; private set; }

    public static string ResolveLogsDirectory(string data_directory) =>
        Path.Combine(data_directory, logs_folder_name);

    public static void Configure(string logs_directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logs_directory);
        Directory.CreateDirectory(logs_directory);
        var logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(logs_directory, $"{file_prefix}.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: retained_days,
                fileSizeLimitBytes: file_size_limit_bytes,
                rollOnFileSizeLimit: true,
                shared: true,
                outputTemplate: output_template)
            .CreateLogger();

        var previous_logger = Interlocked.Exchange(ref _logger, logger);
        previous_logger?.Dispose();
        LogsDirectory = logs_directory;
    }

    public static void Information(string source, string message) =>
        Write(LogEventLevel.Information, source, message);

    public static void Warning(string source, string message) =>
        Write(LogEventLevel.Warning, source, message);

    public static void Error(string source, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Write(LogEventLevel.Error, source, exception.ToString());
    }

    public static void Fatal(string source, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Write(LogEventLevel.Fatal, source, exception.ToString());
    }

    /// <summary>Vacía y cierra el archivo; se llama al salir de la app.</summary>
    public static void Close()
    {
        Interlocked.Exchange(ref _logger, null)?.Dispose();
        LogsDirectory = null;
    }

    private static void Write(LogEventLevel level, string source, string text)
    {
        var logger = _logger;
        if (logger is null)
        {
            return;
        }

        // El registro nunca debe tirar la app abajo, ni siquiera con el disco lleno.
        try
        {
            logger.Write(
                level,
                "[{Source}] {Text:l}",
                string.IsNullOrWhiteSpace(source) ? "App" : source.Trim(),
                LogRedactor.Redact(text));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
