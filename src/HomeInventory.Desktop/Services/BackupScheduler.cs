using HomeInventory.Infrastructure.Backup;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Revisa cada hora si toca el respaldo automático diario y lo hace en
/// segundo plano. Sigue con la app en la bandeja, igual que las alertas.
/// </summary>
public sealed class BackupScheduler : IAsyncDisposable
{
    public static readonly TimeSpan default_interval = TimeSpan.FromHours(1);

    private readonly Func<CancellationToken, Task<BackupResult?>> _run_if_due;
    private readonly Action<Exception>? _on_error;

    private CancellationTokenSource? _stopping;
    private Task? _loop;

    public BackupScheduler(
        Func<CancellationToken, Task<BackupResult?>> run_if_due,
        TimeSpan? interval = null,
        Action<Exception>? on_error = null)
    {
        _run_if_due = run_if_due ?? throw new ArgumentNullException(nameof(run_if_due));
        Interval = interval ?? default_interval;
        if (Interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), "El intervalo debe ser mayor que cero.");
        }

        _on_error = on_error;
    }

    public TimeSpan Interval { get; }

    public bool IsRunning => _loop is not null;

    public BackupResult? LastResult { get; private set; }

    public static BackupScheduler Create(BackupService backup_service, Action<Exception>? on_error = null)
    {
        ArgumentNullException.ThrowIfNull(backup_service);
        return new BackupScheduler(backup_service.RunAutomaticIfDueAsync, on_error: on_error);
    }

    public void Start()
    {
        if (_loop is not null)
        {
            return;
        }

        _stopping = new CancellationTokenSource();
        _loop = RunLoopAsync(_stopping.Token);
    }

    /// <summary>Hace una pasada sin propagar errores.</summary>
    public async Task RunOnceAsync(CancellationToken cancellation_token = default)
    {
        try
        {
            var result = await _run_if_due(cancellation_token);
            if (result is null)
            {
                return;
            }

            LastResult = result;
            if (!result.Verification.IsValid)
            {
                _on_error?.Invoke(new InvalidOperationException(
                    $"El respaldo automático no pasó la verificación: {result.Verification.Message}"));
            }
        }
        catch (OperationCanceledException) when (cancellation_token.IsCancellationRequested)
        {
            // La aplicación se está deteniendo.
        }
        catch (Exception exception)
        {
            // Un disco externo desconectado no debe detener la app: se reintenta
            // en la próxima pasada y el error queda en la configuración.
            _on_error?.Invoke(exception);
        }
    }

    public async Task StopAsync()
    {
        var stopping = _stopping;
        var loop = _loop;
        if (stopping is null || loop is null)
        {
            return;
        }

        _stopping = null;
        _loop = null;
        await stopping.CancelAsync();
        try
        {
            await loop;
        }
        finally
        {
            stopping.Dispose();
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private async Task RunLoopAsync(CancellationToken stopping_token)
    {
        try
        {
            await Task.Yield();
            await RunOnceAsync(stopping_token);

            using var timer = new PeriodicTimer(Interval);
            while (await timer.WaitForNextTickAsync(stopping_token))
            {
                await RunOnceAsync(stopping_token);
            }
        }
        catch (OperationCanceledException) when (stopping_token.IsCancellationRequested)
        {
            // La aplicación se está deteniendo.
        }
    }
}
