using System.Data.Common;
using System.Text.Json;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Infrastructure.Cloud;

/// <summary>
/// Token del bot y clave de Gemini en modo nube: cifrados con la clave de datos
/// en <c>app_settings</c>, así la PC los configura y el servidor los usa.
/// </summary>
public sealed class CloudAssistantSecretStore : IAssistantSecretStore
{
    public const string telegram_key = "assistant.telegram_token";
    public const string gemini_key = "assistant.gemini_key";

    private readonly CloudSettingsStore _settings;

    public CloudAssistantSecretStore(CloudSettingsStore settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public async Task<AssistantSecretStatus> GetStatusAsync(CancellationToken cancellation_token = default)
    {
        var token = await GetTelegramTokenAsync(cancellation_token);
        var key = await GetGeminiKeyAsync(cancellation_token);
        return new AssistantSecretStatus(
            token is not null,
            key is not null,
            token is null ? null : AssistantSecretRules.Mask(token),
            key is null ? null : AssistantSecretRules.Mask(key));
    }

    public Task<string?> GetTelegramTokenAsync(CancellationToken cancellation_token = default) =>
        ReadAsync(telegram_key, cancellation_token);

    public Task<string?> GetGeminiKeyAsync(CancellationToken cancellation_token = default) =>
        ReadAsync(gemini_key, cancellation_token);

    public async Task<Result> SaveTelegramTokenAsync(string token, CancellationToken cancellation_token = default)
    {
        var validation = AssistantSecretRules.ValidateTelegramToken(token);
        return validation.IsFailure
            ? validation
            : await WriteAsync(telegram_key, AssistantSecretRules.Normalize(token), cancellation_token);
    }

    public async Task<Result> SaveGeminiKeyAsync(string key, CancellationToken cancellation_token = default)
    {
        var validation = AssistantSecretRules.ValidateGeminiKey(key);
        return validation.IsFailure
            ? validation
            : await WriteAsync(gemini_key, AssistantSecretRules.Normalize(key), cancellation_token);
    }

    public Task<Result> DeleteTelegramTokenAsync(CancellationToken cancellation_token = default) =>
        DeleteAsync(telegram_key, cancellation_token);

    public Task<Result> DeleteGeminiKeyAsync(CancellationToken cancellation_token = default) =>
        DeleteAsync(gemini_key, cancellation_token);

    private async Task<string?> ReadAsync(string key, CancellationToken cancellation_token)
    {
        try
        {
            return await _settings.GetSecretAsync(key, cancellation_token);
        }
        catch (DbException)
        {
            return null;
        }
    }

    private async Task<Result> WriteAsync(string key, string value, CancellationToken cancellation_token)
    {
        try
        {
            await _settings.SetSecretAsync(key, value, cancellation_token);
            return Result.Success();
        }
        catch (DbException)
        {
            return Result.Failure(AssistantErrors.SettingsUnavailable);
        }
    }

    private async Task<Result> DeleteAsync(string key, CancellationToken cancellation_token)
    {
        try
        {
            await _settings.DeleteAsync(key, cancellation_token);
            return Result.Success();
        }
        catch (DbException)
        {
            return Result.Failure(AssistantErrors.SettingsUnavailable);
        }
    }
}

/// <summary>
/// Lista blanca y preferencias del asistente en modo nube. Es compartida: la
/// PC agrega o quita chats y el servidor avanza los cursores de avisos, por
/// eso <see cref="AssistantAccessService"/> relee antes de cada cambio.
/// </summary>
public sealed class CloudAssistantAccessStore : ISharedAssistantAccessStore
{
    public const string access_key = "assistant.access";

    private static readonly JsonSerializerOptions json_options = new(JsonSerializerDefaults.Web);

    private readonly CloudSettingsStore _settings;

    public CloudAssistantAccessStore(CloudSettingsStore settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public async Task<AssistantAccessSettings> LoadAsync(CancellationToken cancellation_token = default)
    {
        try
        {
            var json = await _settings.GetAsync(access_key, cancellation_token);
            return string.IsNullOrWhiteSpace(json)
                ? AssistantAccessSettings.Default
                : JsonSerializer.Deserialize<AssistantAccessSettings>(json, json_options) ?? AssistantAccessSettings.Default;
        }
        catch (Exception exception) when (exception is DbException or JsonException)
        {
            return AssistantAccessSettings.Default;
        }
    }

    public async Task<Result> SaveAsync(AssistantAccessSettings settings, CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        try
        {
            await _settings.SetAsync(access_key, JsonSerializer.Serialize(settings, json_options), cancellation_token);
            return Result.Success();
        }
        catch (DbException)
        {
            return Result.Failure(AssistantErrors.SettingsUnavailable);
        }
    }
}

/// <summary>
/// Código de vinculación compartido en modo nube: lo genera Ajustes en la PC y
/// lo canjea el bot en el servidor. Se guarda cifrado y vence a los 10 minutos.
/// </summary>
public sealed class CloudAssistantPairingStore
{
    public const string pairing_key = "assistant.pairing";

    private static readonly JsonSerializerOptions json_options = new(JsonSerializerDefaults.Web);

    private readonly CloudSettingsStore _settings;

    public CloudAssistantPairingStore(CloudSettingsStore settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public async Task PublishAsync(AssistantPairingSnapshot? snapshot, CancellationToken cancellation_token = default)
    {
        if (snapshot is null)
        {
            await _settings.DeleteAsync(pairing_key, cancellation_token);
            return;
        }

        await _settings.SetSecretAsync(pairing_key, JsonSerializer.Serialize(snapshot, json_options), cancellation_token);
    }

    public async Task<AssistantPairingSnapshot?> LoadAsync(CancellationToken cancellation_token = default)
    {
        var json = await _settings.GetSecretAsync(pairing_key, cancellation_token);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<AssistantPairingSnapshot>(json, json_options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
