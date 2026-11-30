using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HomeInventory.Api.Notifications;

/// <summary>
/// Ejecuta el evaluador de alertas al arrancar y después cada
/// <see cref="AlertEvaluationOptions.Interval"/>. Cada pasada usa un ámbito
/// propio para obtener un contexto de base de datos independiente.
/// </summary>
public sealed class AlertEvaluationBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scope_factory;
    private readonly AlertEvaluationOptions _options;
    private readonly ILogger<AlertEvaluationBackgroundService> _logger;

    public AlertEvaluationBackgroundService(
        IServiceScopeFactory scope_factory,
        AlertEvaluationOptions options,
        ILogger<AlertEvaluationBackgroundService> logger)
    {
        _scope_factory = scope_factory;
        _options = options;
        _logger = logger;
    }

    /// <summary>Ejecuta una pasada del evaluador en un ámbito nuevo.</summary>
    public async Task<Result<AlertEvaluationResult>> EvaluateOnceAsync(
        CancellationToken cancellation_token = default)
    {
        using var scope = _scope_factory.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<EvaluateAlertsHandler>();
        return await handler.HandleAsync(cancellation_token);
    }

    protected override async Task ExecuteAsync(CancellationToken stopping_token)
    {
        try
        {
            if (_options.RunOnStartup)
            {
                await RunSafelyAsync(stopping_token);
            }

            using var timer = new PeriodicTimer(_options.Interval);
            while (await timer.WaitForNextTickAsync(stopping_token))
            {
                await RunSafelyAsync(stopping_token);
            }
        }
        catch (OperationCanceledException) when (stopping_token.IsCancellationRequested)
        {
            // La aplicación se está deteniendo.
        }
    }

    private async Task RunSafelyAsync(CancellationToken stopping_token)
    {
        try
        {
            var result = await EvaluateOnceAsync(stopping_token);
            if (result.IsFailure)
            {
                _logger.LogWarning(
                    "La evaluación de alertas falló: {Code} · {Message}",
                    result.Error!.Code,
                    result.Error.Message);
                return;
            }

            var summary = result.Value!;
            _logger.LogInformation(
                "Alertas evaluadas: {Created} creadas, {Reopened} reabiertas y {Resolved} resueltas.",
                summary.CreatedCount,
                summary.ReopenedCount,
                summary.ResolvedCount);
        }
        catch (OperationCanceledException) when (stopping_token.IsCancellationRequested)
        {
            // La aplicación se está deteniendo.
        }
        catch (Exception exception)
        {
            // Un fallo puntual no debe detener el servicio ni la aplicación.
            _logger.LogError(exception, "Error inesperado al evaluar las alertas.");
        }
    }
}
