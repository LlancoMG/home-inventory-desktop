using HomeInventory.Application.Assistant;

namespace HomeInventory.Infrastructure.Cloud;

/// <summary>
/// En el servidor, trae cada pocos segundos lo que la PC cambió en Ajustes: la
/// lista blanca, el código de vinculación y las credenciales. Indica cuándo hay
/// que reiniciar el bot (credenciales, activación, grupos o modelo distintos).
/// </summary>
public sealed class CloudAssistantSync
{
    private readonly CloudSettingsStore _settings;
    private readonly AssistantAccessService _access;
    private readonly AssistantPairingService _pairing;
    private readonly CloudAssistantPairingStore _pairing_store;

    private string? _last_fingerprint;

    public CloudAssistantSync(
        CloudSettingsStore settings,
        AssistantAccessService access,
        AssistantPairingService pairing,
        CloudAssistantPairingStore pairing_store)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _access = access ?? throw new ArgumentNullException(nameof(access));
        _pairing = pairing ?? throw new ArgumentNullException(nameof(pairing));
        _pairing_store = pairing_store ?? throw new ArgumentNullException(nameof(pairing_store));
    }

    /// <returns><c>true</c> si cambió algo que obliga a reiniciar el bot.</returns>
    public async Task<bool> SyncAsync(CancellationToken cancellation_token = default)
    {
        await _access.RefreshAsync(cancellation_token);
        ApplyPairing(await _pairing_store.LoadAsync(cancellation_token));

        var fingerprint = string.Join(
            '|',
            await _settings.GetVersionAsync(CloudAssistantSecretStore.telegram_key, cancellation_token),
            await _settings.GetVersionAsync(CloudAssistantSecretStore.gemini_key, cancellation_token),
            _access.IsEnabled,
            _access.AllowGroups,
            _access.Model);
        var changed = _last_fingerprint is not null && _last_fingerprint != fingerprint;
        _last_fingerprint = fingerprint;
        return changed;
    }

    /// <summary>
    /// Un código que este proceso ya canjeó no vuelve a quedar disponible aunque la
    /// base todavía tenga la copia sin usar (se publica en segundo plano).
    /// </summary>
    public void ApplyPairing(AssistantPairingSnapshot? published)
    {
        var current = _pairing.Export();
        if (current == published)
        {
            return;
        }

        if (current is { Used: true } && published is not null && published.Code == current.Code)
        {
            return;
        }

        _pairing.Import(published);
    }
}
