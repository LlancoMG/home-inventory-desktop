using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Infrastructure.Assistant;
using HomeInventory.Infrastructure.Cloud;
using HomeInventory.Infrastructure.Hosting;

namespace HomeInventory.Server;

/// <summary>
/// Ciclo de vida del servidor: espera a la base, aplica migraciones, arranca las
/// alertas de todos los hogares y un bot por hogar (T-15.04), y sincroniza Ajustes
/// cada pocos segundos. Los hogares nuevos suman su bot y los eliminados lo apagan
/// sin reiniciar el proceso.
/// </summary>
public sealed class CloudServerWorker : BackgroundService
{
    public static readonly TimeSpan sync_interval = TimeSpan.FromSeconds(5);
    public const string heartbeat_file_name = "heartbeat";

    private readonly CloudServerOptions _options;
    private readonly ILogger<CloudServerWorker> _logger;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly Dictionary<Guid, HouseholdAssistantRunner> _runners = [];

    public CloudServerWorker(CloudServerOptions options, ILogger<CloudServerWorker> logger, IHostApplicationLifetime lifetime)
    {
        _options = options;
        _logger = logger;
        _lifetime = lifetime;
    }

    protected override async Task ExecuteAsync(CancellationToken stopping_token)
    {
        Directory.CreateDirectory(_options.DataDirectory);
        var root = new CloudInventoryStore(_options.Connection, _options.DataDirectory, Guid.Empty);
        await WaitForDatabaseAsync(root, stopping_token);
        await MoveLegacyAssistantFilesAsync(root, stopping_token);

        await using var alerts = new AlertEvaluationService(
            cancellation_token => EvaluateAllHouseholdsAsync(root, cancellation_token),
            on_error: exception => _logger.LogError(exception, "Falló la evaluación de alertas."));
        alerts.Start();

        try
        {
            using var timer = new PeriodicTimer(sync_interval);
            do
            {
                try
                {
                    await File.WriteAllTextAsync(Path.Combine(_options.DataDirectory, heartbeat_file_name), DateTimeOffset.UtcNow.ToString("O"), stopping_token);
                    await SyncRunnersAsync(root, stopping_token);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogWarning(exception, "Falló la sincronización con la base; se reintenta.");
                }
            }
            while (await WaitTickAsync(timer, stopping_token));
        }
        finally
        {
            foreach (var runner in _runners.Values)
            {
                await runner.DisposeAsync();
            }

            _runners.Clear();
        }
    }

    /// <summary>Arranca el bot de los hogares nuevos, apaga el de los eliminados y sincroniza el resto.</summary>
    private async Task SyncRunnersAsync(CloudInventoryStore root, CancellationToken stopping_token)
    {
        var household_ids = await root.ListHouseholdIdsAsync(stopping_token);
        foreach (var removed_id in _runners.Keys.Except(household_ids).ToList())
        {
            _logger.LogInformation("El hogar {HouseholdId} ya no está; se apaga su bot.", removed_id);
            await _runners[removed_id].DisposeAsync();
            _runners.Remove(removed_id);
        }

        foreach (var household_id in household_ids)
        {
            try
            {
                if (_runners.TryGetValue(household_id, out var runner))
                {
                    await runner.SyncAsync(stopping_token);
                    continue;
                }

                _logger.LogInformation("Arranca el bot del hogar {HouseholdId}.", household_id);
                _runners[household_id] = await HouseholdAssistantRunner.StartAsync(root, household_id, _logger, stopping_token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Un hogar con problemas no frena el bot de los demás.
                _logger.LogWarning(exception, "Falló el bot del hogar {HouseholdId}; se reintenta.", household_id);
            }
        }
    }

    /// <summary>
    /// El registro y el cursor de Telegram del bot único de la versión anterior pasan
    /// a la carpeta del hogar que lo usaba.
    /// </summary>
    private async Task MoveLegacyAssistantFilesAsync(CloudInventoryStore root, CancellationToken stopping_token)
    {
        var value = await root.CreateSettingsStore().GetAsync(CloudSettingsStore.server_household_key, stopping_token);
        if (Guid.TryParse(value, out var household_id) &&
            AssistantSettingsPaths.MoveLegacyFiles(_options.DataDirectory, household_id) > 0)
        {
            _logger.LogInformation("Los archivos del asistente anterior pasaron al hogar {HouseholdId}.", household_id);
        }
    }

    private static async Task<bool> WaitTickAsync(PeriodicTimer timer, CancellationToken stopping_token)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stopping_token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task WaitForDatabaseAsync(CloudInventoryStore root, CancellationToken stopping_token)
    {
        while (true)
        {
            var prepared = await root.PrepareAsync(stopping_token);
            if (prepared.IsSuccess)
            {
                _logger.LogInformation("Base lista: {Database}.", _options.Connection);
                return;
            }

            if (prepared.Error == CloudErrors.WrongDataKey)
            {
                // Con otra clave las fotos y los secretos no se podrían leer: no se sigue.
                _logger.LogCritical("{Message}", prepared.Error.Message);
                _lifetime.StopApplication();
                throw new OperationCanceledException(prepared.Error.Message);
            }

            _logger.LogWarning("La base todavía no responde ({Message}); se reintenta.", prepared.Error!.Message);
            await Task.Delay(TimeSpan.FromSeconds(5), stopping_token);
        }
    }

    private static async Task<Result<AlertEvaluationResult>> EvaluateAllHouseholdsAsync(
        CloudInventoryStore root,
        CancellationToken cancellation_token)
    {
        var clock = new SystemClock();
        var total = new AlertEvaluationResult(0, 0, 0);
        foreach (var household_id in await root.ListHouseholdIdsAsync(cancellation_token))
        {
            await using var db_context = root.ForHousehold(household_id).CreateContext();
            var result = await new EvaluateAlertsHandler(db_context, clock).HandleAsync(cancellation_token);
            if (result.IsFailure)
            {
                return result;
            }

            total = new AlertEvaluationResult(
                total.CreatedCount + result.Value!.CreatedCount,
                total.ReopenedCount + result.Value.ReopenedCount,
                total.ResolvedCount + result.Value.ResolvedCount);
        }

        return Result<AlertEvaluationResult>.Success(total);
    }
}
