using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace HomeInventory.Api.Notifications;

public static class AlertEvaluationSetup
{
    /// <summary>
    /// Registra el evaluador periódico de alertas. El host decide activarlo;
    /// por defecto se ejecuta al arrancar y cada hora.
    /// </summary>
    public static IServiceCollection AddHomeInventoryAlertEvaluation(
        this IServiceCollection services,
        AlertEvaluationOptions? options = null)
    {
        var effective_options = options ?? new AlertEvaluationOptions();
        effective_options.Validate();

        services.TryAddSingleton(effective_options);
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IHostedService, AlertEvaluationBackgroundService>());

        return services;
    }
}
