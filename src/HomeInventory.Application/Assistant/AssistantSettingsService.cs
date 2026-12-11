using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

public sealed record AssistantSettingsDto(
    bool Enabled,
    bool AllowGroups,
    string Model,
    bool HasTelegramToken,
    bool HasGeminiKey,
    string? TelegramTokenMask,
    string? GeminiKeyMask,
    IReadOnlyList<AssistantChatAccess> Chats)
{
    /// <summary>Cuándo manda el bot los avisos (T-14.16).</summary>
    public AssistantNotificationSchedule NotificationSchedule { get; init; } = AssistantNotificationSchedule.Default;

    public bool IsReady => Enabled && HasTelegramToken && HasGeminiKey;
}

/// <summary>
/// Fachada de configuración que usa Ajustes. Combina el estado enmascarado de
/// las credenciales con la lista blanca y las preferencias no secretas.
/// </summary>
public sealed class AssistantSettingsService
{
    private readonly IAssistantSecretStore _secrets;
    private readonly AssistantAccessService _access;
    private readonly AssistantPairingService _pairing;

    public AssistantSettingsService(
        IAssistantSecretStore secrets,
        AssistantAccessService access,
        AssistantPairingService pairing)
    {
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _access = access ?? throw new ArgumentNullException(nameof(access));
        _pairing = pairing ?? throw new ArgumentNullException(nameof(pairing));
    }

    public AssistantPairingService Pairing => _pairing;

    public async Task<AssistantSettingsDto> GetAsync(
        CancellationToken cancellation_token = default)
    {
        await _access.InitializeAsync(cancellation_token);
        var secrets = await _secrets.GetStatusAsync(cancellation_token);
        return new AssistantSettingsDto(
            _access.IsEnabled,
            _access.AllowGroups,
            _access.Model,
            secrets.HasTelegramToken,
            secrets.HasGeminiKey,
            secrets.TelegramTokenMask,
            secrets.GeminiKeyMask,
            _access.Chats)
        {
            NotificationSchedule = _access.NotificationSchedule
        };
    }

    public async Task<Result> SetTelegramTokenAsync(
        string? token,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return await _secrets.DeleteTelegramTokenAsync(cancellation_token);
        }

        var validation = AssistantSecretRules.ValidateTelegramToken(token);
        return validation.IsFailure
            ? validation
            : await _secrets.SaveTelegramTokenAsync(token, cancellation_token);
    }

    public async Task<Result> SetGeminiKeyAsync(
        string? key,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return await _secrets.DeleteGeminiKeyAsync(cancellation_token);
        }

        var validation = AssistantSecretRules.ValidateGeminiKey(key);
        return validation.IsFailure
            ? validation
            : await _secrets.SaveGeminiKeyAsync(key, cancellation_token);
    }

    public Task<Result> SetEnabledAsync(
        bool enabled,
        CancellationToken cancellation_token = default) =>
        _access.SetEnabledAsync(enabled, cancellation_token);

    public Task<Result> SetAllowGroupsAsync(
        bool allow_groups,
        CancellationToken cancellation_token = default) =>
        _access.SetAllowGroupsAsync(allow_groups, cancellation_token);

    public Task<Result> SetNotificationScheduleAsync(
        AssistantNotificationSchedule schedule,
        CancellationToken cancellation_token = default) =>
        _access.SetNotificationScheduleAsync(schedule, cancellation_token);

    public Task<Result> SetModelAsync(
        string model,
        CancellationToken cancellation_token = default) =>
        _access.SetModelAsync(model, cancellation_token);

    public Task<Result> RevokeChatAsync(
        long chat_id,
        CancellationToken cancellation_token = default) =>
        _access.RevokeChatAsync(chat_id, cancellation_token);

    public string GeneratePairingCode(Guid linked_user_id, DateTimeOffset now) =>
        _pairing.GenerateCode(linked_user_id, now);

    public void RevokePairingCode() => _pairing.RevokeCode();
}
