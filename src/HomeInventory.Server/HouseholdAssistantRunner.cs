using HomeInventory.Application.Assistant;
using HomeInventory.Infrastructure.Assistant;
using HomeInventory.Infrastructure.Cloud;
using HomeInventory.Infrastructure.Hosting;

namespace HomeInventory.Server;

/// <summary>
/// El bot de un hogar en el servidor (T-15.04): cada hogar tiene su propio token,
/// clave de Gemini, chats autorizados y código de vinculación. Un mismo bot atiende
/// a todas las personas vinculadas del hogar, cada una desde su celular.
/// </summary>
public sealed class HouseholdAssistantRunner : IAsyncDisposable
{
    private readonly AssistantHostService _host;
    private readonly CloudAssistantSync _sync;
    private readonly ILogger _logger;

    private HouseholdAssistantRunner(Guid household_id, AssistantHostService host, CloudAssistantSync sync, ILogger logger)
    {
        HouseholdId = household_id;
        _host = host;
        _sync = sync;
        _logger = logger;
    }

    public Guid HouseholdId { get; }

    public AssistantHostState State => _host.Status.State;

    public static async Task<HouseholdAssistantRunner> StartAsync(
        CloudInventoryStore root,
        Guid household_id,
        ILogger logger,
        CancellationToken cancellation_token)
    {
        var store = root.ForHousehold(household_id);
        var settings = root.CreateSettingsStore().ForHousehold(household_id);
        var access = new AssistantAccessService(new CloudAssistantAccessStore(settings));
        var pairing = new AssistantPairingService();
        var pairing_store = new CloudAssistantPairingStore(settings);
        pairing.CodeChanged += (_, _) => _ = PublishPairingAsync(pairing_store, pairing.Export(), logger);
        var host = new AssistantHostService(
            store,
            new CloudAssistantSecretStore(settings),
            access,
            pairing,
            new AssistantRateLimiter(),
            new FileAssistantAuditLog(store.AssistantDirectory));
        host.StatusChanged += (_, _) => logger.LogInformation(
            "Asistente del hogar {HouseholdId}: {State}. {Message}",
            household_id,
            host.Status.State,
            host.Status.Message);

        var sync = new CloudAssistantSync(settings, access, pairing, pairing_store);
        await sync.SyncAsync(cancellation_token);
        await host.StartAsync(cancellation_token);
        return new HouseholdAssistantRunner(household_id, host, sync, logger);
    }

    /// <summary>Trae los cambios de Ajustes y reinicia el bot si hace falta o si quedó con error.</summary>
    public async Task SyncAsync(CancellationToken cancellation_token)
    {
        if (await _sync.SyncAsync(cancellation_token))
        {
            _logger.LogInformation("Cambiaron los ajustes del asistente del hogar {HouseholdId}; se reinicia su bot.", HouseholdId);
            await _host.RestartAsync(cancellation_token);
            return;
        }

        // Si el bot quedó con error (por ejemplo, Telegram sin red), se reintenta.
        if (_host.Status.State == AssistantHostState.Error)
        {
            await _host.RestartAsync(cancellation_token);
        }
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static async Task PublishPairingAsync(CloudAssistantPairingStore store, AssistantPairingSnapshot? snapshot, ILogger logger)
    {
        try
        {
            await store.PublishAsync(snapshot);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "No se pudo publicar el estado del código de vinculación.");
        }
    }
}
