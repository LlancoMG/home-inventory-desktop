using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// WPF admite una sola <see cref="System.Windows.Application"/> por proceso y queda ligada al
/// hilo que la crea. Antes la creaba la primera prueba que la necesitaba; si
/// esa misma prueba cerraba una ventana, la app compartida se apagaba
/// (<see cref="ShutdownMode.OnLastWindowClose"/>) y fallaban decenas de pruebas
/// WPF posteriores según el orden de ejecución. Se crea aquí, antes de cualquier
/// prueba, en un hilo propio que nunca cierra ventanas y con cierre explícito.
/// </summary>
internal static class SharedWpfApplication
{
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255", Justification = "Inicialización única del ensamblado de pruebas WPF.")]
    internal static void Start()
    {
        if (System.Windows.Application.Current is not null)
        {
            return;
        }

        using var created = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            created.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Application WPF de las pruebas"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        created.Wait();
    }
}
