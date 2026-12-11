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
    public static void Main()
    {
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
