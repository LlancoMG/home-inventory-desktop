using System.Runtime.InteropServices;
using System.Threading;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Permite una sola copia de la app por usuario de Windows. Dos copias usaban
/// a la vez el mismo bot de Telegram, evaluaban alertas y respaldos por
/// separado y bloqueaban los archivos al compilar; como la X oculta la ventana
/// en la bandeja, la segunda copia pasaba inadvertida. Si ya hay una abierta,
/// la nueva le pide que muestre su ventana y termina.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string default_name = "HomeInventory.Desktop";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show_request;
    private readonly RegisteredWaitHandle _show_registration;
    private bool _disposed;

    private SingleInstanceGuard(Mutex mutex, EventWaitHandle show_request)
    {
        _mutex = mutex;
        _show_request = show_request;
        _show_registration = ThreadPool.RegisterWaitForSingleObject(
            _show_request,
            (_, _) => ShowRequested?.Invoke(this, EventArgs.Empty),
            state: null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    /// <summary>Otra copia pidió mostrar la ventana. Llega desde un hilo del grupo de subprocesos.</summary>
    public event EventHandler? ShowRequested;

    /// <summary>
    /// Toma la exclusividad o devuelve <c>null</c> si otra copia la tiene.
    /// <paramref name="wait"/> sirve al reiniciar la app: la copia anterior
    /// todavía se está cerrando y la nueva la espera.
    /// </summary>
    public static SingleInstanceGuard? TryAcquire(string name, TimeSpan wait)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var mutex = new Mutex(initiallyOwned: false, MutexName(name));
        bool acquired;
        try
        {
            acquired = mutex.WaitOne(wait);
        }
        catch (AbandonedMutexException)
        {
            // La copia anterior terminó sin liberarla (por ejemplo, se cerró a la fuerza).
            acquired = true;
        }

        if (!acquired)
        {
            mutex.Dispose();
            return null;
        }

        var show_request = new EventWaitHandle(false, EventResetMode.AutoReset, EventName(name));
        return new SingleInstanceGuard(mutex, show_request);
    }

    /// <summary>Pide a la copia abierta que muestre su ventana. Devuelve <c>false</c> si no hay ninguna.</summary>
    public static bool SignalExistingInstance(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!EventWaitHandle.TryOpenExisting(EventName(name), out var show_request))
        {
            return false;
        }

        // Windows no deja que otro proceso pase su ventana al frente sin permiso;
        // quien la pide (esta copia, que el usuario acaba de abrir) se lo cede.
        _ = AllowSetForegroundWindow(any_process);
        using (show_request)
        {
            return show_request.Set();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _show_registration.Unregister(null);
        _show_request.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }

    private const int any_process = -1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int process_id);

    // «Local\» limita la exclusividad a la sesión del usuario actual de Windows.
    private static string MutexName(string name) => $@"Local\{name}.Instance";

    private static string EventName(string name) => $@"Local\{name}.Show";
}
