using System.Diagnostics;
using System.Globalization;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Reinicia la app: las operaciones de mantenimiento (cambio de clave,
/// restauración de un respaldo) se aplican al iniciar, antes de abrir la base.
/// La instancia nueva espera a que la anterior termine para que ninguna
/// conexión siga abierta sobre la base mientras se modifica.
/// </summary>
public static class AppRestart
{
    public const string wait_for_process_argument = "--after-exit";

    private static readonly TimeSpan previous_instance_timeout = TimeSpan.FromSeconds(30);

    /// <summary>Cuánto espera la copia nueva a que la anterior termine al reiniciar.</summary>
    public static TimeSpan PreviousInstanceTimeout => previous_instance_timeout;

    /// <summary>
    /// Cierre ordenado que registra la app (detiene el asistente y los servicios sin
    /// bloquear la interfaz). Si no hay ninguno, se arranca la copia nueva y se sale.
    /// </summary>
    public static Action? OrderlyRestart { get; set; }

    public static void Restart()
    {
        if (OrderlyRestart is { } orderly_restart)
        {
            orderly_restart();
            return;
        }

        StartNewInstance();
        System.Windows.Application.Current?.Shutdown(0);
    }

    /// <summary>Arranca la copia nueva, que espera a que esta termine antes de abrir la base.</summary>
    public static void StartNewInstance()
    {
        if (Environment.ProcessPath is { Length: > 0 } process_path)
        {
            var start_info = new ProcessStartInfo(process_path) { UseShellExecute = false };
            start_info.ArgumentList.Add(wait_for_process_argument);
            start_info.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            Process.Start(start_info);
        }
    }

    /// <summary>
    /// Devuelve el proceso que hay que esperar según los argumentos, o
    /// <c>null</c> si la app no se inició desde un reinicio.
    /// </summary>
    public static int? ParsePreviousProcessId(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (string.Equals(arguments[index], wait_for_process_argument, StringComparison.Ordinal)
                && int.TryParse(arguments[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var process_id))
            {
                return process_id;
            }
        }

        return null;
    }

    public static async Task WaitForPreviousInstanceAsync(IReadOnlyList<string> arguments)
    {
        if (ParsePreviousProcessId(arguments) is not { } process_id)
        {
            return;
        }

        try
        {
            using var previous = Process.GetProcessById(process_id);
            using var timeout = new CancellationTokenSource(previous_instance_timeout);
            await previous.WaitForExitAsync(timeout.Token);
        }
        catch (ArgumentException)
        {
            // El proceso anterior ya terminó.
        }
        catch (OperationCanceledException)
        {
            // Si no termina a tiempo se sigue: la base sigue protegida por SQLite.
        }
    }
}
