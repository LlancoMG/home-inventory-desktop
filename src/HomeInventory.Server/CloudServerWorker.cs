using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Infrastructure.Assistant;
using HomeInventory.Infrastructure.Cloud;
using HomeInventory.Infrastructure.Hosting;

namespace HomeInventory.Server;

/// <summary>
/// Ciclo de vida del servidor: espera a la base, aplica migraciones, espera a
/// que la PC elija el hogar (al migrar a la nube), arranca alertas y bot, y
/// sincroniza Ajustes cada pocos segundos. Si la PC cambia el hogar del bot,
/// el proceso termina y Docker lo reinicia con el nuevo.
/// </summary>
public sealed class CloudServerWorker : BackgroundService
{
    public static readonly TimeSpan sync_interval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan wait_interval = TimeSpan.FromSeconds(30);
    public const string heartbeat_file_name = "heartbeat";

    private readonly CloudServerOptions _options;
    private readonly ILogger<CloudServerWorker> _logger;
    private readonly IHostApplicationLifetime _lifetime;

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

        var settings = root.CreateSettingsStore();
        var household_id = await WaitForHouseholdAsync(settings, stopping_token);
        var store = root.ForHousehold(household_id);
        _logger.LogInformation("Hogar del asistente: {HouseholdId}.", household_id);

        await using var alerts = new AlertEvaluationService(
            cancellation_token => EvaluateAllHouseholdsAsync(root, cancellation_token),
            on_error: exception => _logger.LogError(exception, "Falló la evaluación de alertas."));
        alerts.Start();

        var access = new AssistantAccessService(new CloudAssistantAccessStore(settings));
        var pairing = new AssistantPairingService();
        var pairing_store = new CloudAssistantPairingStore(settings);
        pairing.CodeChanged += (_, _) => _ = PublishPairingAsync(pairing_store, pairing.Export());
        await using var host = new AssistantHostService(
            store,
            new CloudAssistantSecretStore(settings),
            access,
            pairing,
            new AssistantRateLimiter(),
            new FileAssistantAuditLog(_options.DataDirectory));
        host.StatusChanged += (_, _) => _logger.LogInformation("Asistente: {State}. {Message}", host.Status.State, host.Status.Message);

        var sync = new CloudAssistantSync(settings, access, pairing, pairing_store);
        await sync.SyncAsync(stopping_token);
        await host.StartAsync(stopping_token);

        using var timer = new PeriodicTimer(sync_interval);
        while (await WaitTickAsync(timer, stopping_token))
        {
            try
            {
                await File.WriteAllTextAsync(Path.Combine(_options.DataDirectory, heartbeat_file_name), DateTimeOffset.UtcNow.ToString("O"), stopping_token);
                if (await sync.SyncAsync(stopping_token))
                {
                    _logger.LogInformation("Cambiaron los ajustes del asistente; se reinicia el bot.");
                    await host.RestartAsync(stopping_token);
                }

                if (await settings.GetAsync(CloudSettingsStore.server_household_key, stopping_token) is { } current &&
                    Guid.TryParse(current, out var current_id) && current_id != household_id)
                {
                    _logger.LogInformation("Cambió el hogar del asistente; el servidor se reinicia.");
                    _lifetime.StopApplication();
                    return;
                }

                // Si el bot quedó con error (por ejemplo, Telegram sin red), se reintenta.
                if (host.Status.State == AssistantHostState.Error)
                {
                    await host.RestartAsync(stopping_token);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "Falló la sincronización con la base; se reintenta.");
            }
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

    private async Task<Guid> WaitForHouseholdAsync(CloudSettingsStore settings, CancellationToken stopping_token)
    {
        while (true)
        {
            var value = await settings.GetAsync(CloudSettingsStore.server_household_key, stopping_token);
            if (Guid.TryParse(value, out var household_id) && household_id != Guid.Empty)
            {
                return household_id;
            }

            _logger.LogInformation("Esperando a que la app de escritorio pase los datos a la nube.");
            await Task.Delay(wait_interval, stopping_token);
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

    private async Task PublishPairingAsync(CloudAssistantPairingStore store, AssistantPairingSnapshot? snapshot)
    {
        try
        {
            await store.PublishAsync(snapshot);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "No se pudo publicar el estado del código de vinculación.");
        }
    }
}
