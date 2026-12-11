using HomeInventory.Desktop.Services;
using Velopack;

namespace HomeInventory.Desktop;

/// <summary>
/// Punto de entrada (T-12.04). Velopack necesita correr primero: al instalar,
/// actualizar o desinstalar llama al ejecutable con argumentos propios, crea o
/// quita los accesos directos y termina sin abrir la interfaz. En un arranque
/// normal no hace nada y sigue con la App de WPF.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().Run();

        // Al reiniciar (restaurar respaldo, cambiar la clave) la copia anterior
        // todavía se está cerrando: la nueva la espera en lugar de rendirse.
        var wait = AppRestart.ParsePreviousProcessId(args) is null
            ? TimeSpan.Zero
            : AppRestart.PreviousInstanceTimeout;
        using var guard = SingleInstanceGuard.TryAcquire(SingleInstanceGuard.default_name, wait);
        if (guard is null)
        {
            SingleInstanceGuard.SignalExistingInstance(SingleInstanceGuard.default_name);
            return;
        }

        var app = new App();
        guard.ShowRequested += (_, _) => app.Dispatcher.BeginInvoke(app.ShowFromOtherInstance);
        app.InitializeComponent();
        app.Run();
    }
}
