using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Desktop.Data;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Ejecuta el evaluador de alertas (vencimientos, stock mínimo y préstamos)
/// al arrancar y después cada <see cref="Interval"/>, dentro del proceso de
/// escritorio. Cada pasada usa un contexto de base de datos propio.
/// </summary>
public sealed class AlertEvaluationService : IAsyncDisposable
{
    public static readonly TimeSpan default_interval = TimeSpan.FromHours(1);

    private readonly Func<CancellationToken, Task<Result<AlertEvaluationResult>>> _evaluate;
    private readonly Action<Exception>? _on_error;

    private CancellationTokenSource? _stopping;
    private Task? _loop;

    public AlertEvaluationService(
        Func<CancellationToken, Task<Result<AlertEvaluationResult>>> evaluate,
        TimeSpan? interval = null,
        Action<Exception>? on_error = null)
    {
        _evaluate = evaluate ?? throw new ArgumentNullException(nameof(evaluate));
        Interval = interval ?? default_interval;
        if (Interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(interval),
                "El intervalo de evaluación debe ser mayor que cero.");
        }

        _on_error = on_error;
    }

    public TimeSpan Interval { get; }

    public bool IsRunning => _loop is not null;

    public AlertEvaluationResult? LastResult { get; private set; }

    public static AlertEvaluationService Create(
        InventoryDatabase database,
        Action<Exception>? on_error = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        var clock = new SystemClock();
        return new AlertEvaluationService(
            async cancellation_token =>
            {
                await using var db_context = database.CreateContext();
                var handler = new EvaluateAlertsHandler(db_context, clock);
                return await handler.HandleAsync(cancellation_token);
            },
            on_error: on_error);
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

    /// <summary>Ejecuta una pasada sin propagar errores.</summary>
    public async Task EvaluateOnceAsync(CancellationToken cancellation_token = default)
    {
        try
        {
            var result = await _evaluate(cancellation_token);
            if (result.IsFailure)
            {
                _on_error?.Invoke(new InvalidOperationException(
                    $"La evaluación de alertas falló: {result.Error!.Code} · {result.Error.Message}"));
                return;
            }

            LastResult = result.Value;
        }
        catch (OperationCanceledException) when (cancellation_token.IsCancellationRequested)
        {
            // La aplicación se está deteniendo.
        }
        catch (Exception exception)
        {
            // Un fallo puntual no debe detener el temporizador ni la aplicación.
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
            // Cede el hilo para que el arranque de la interfaz no espere la primera pasada.
            await Task.Yield();
            await EvaluateOnceAsync(stopping_token);

            using var timer = new PeriodicTimer(Interval);
            while (await timer.WaitForNextTickAsync(stopping_token))
            {
                await EvaluateOnceAsync(stopping_token);
            }
        }
        catch (OperationCanceledException) when (stopping_token.IsCancellationRequested)
        {
            // La aplicación se está deteniendo.
        }
    }
}
