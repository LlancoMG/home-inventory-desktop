using System.Text;
using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Estado enmascarado de las credenciales. La aplicación nunca devuelve el
/// token ni la clave completos a la interfaz.
/// </summary>
public sealed record AssistantSecretStatus(
    bool HasTelegramToken,
    bool HasGeminiKey,
    string? TelegramTokenMask,
    string? GeminiKeyMask)
{
    public static readonly AssistantSecretStatus Empty = new(false, false, null, null);
}

/// <summary>
/// Almacén de las credenciales del asistente. La implementación concreta las
/// cifra con DPAPI en el perfil de Windows y no las registra.
/// </summary>
public interface IAssistantSecretStore
{
    Task<AssistantSecretStatus> GetStatusAsync(
        CancellationToken cancellation_token = default);

    Task<string?> GetTelegramTokenAsync(
        CancellationToken cancellation_token = default);

    Task<string?> GetGeminiKeyAsync(
        CancellationToken cancellation_token = default);

    Task<Result> SaveTelegramTokenAsync(
        string token,
        CancellationToken cancellation_token = default);

    Task<Result> SaveGeminiKeyAsync(
        string key,
        CancellationToken cancellation_token = default);

    Task<Result> DeleteTelegramTokenAsync(
        CancellationToken cancellation_token = default);

    Task<Result> DeleteGeminiKeyAsync(
        CancellationToken cancellation_token = default);
}

/// <summary>
/// Reglas de formato compartidas por el almacén y Ajustes. No se aceptan
/// espacios ni credenciales vacías; el valor completo nunca se muestra.
/// </summary>
public static class AssistantSecretRules
{
    public const int maximum_secret_length = 256;
    public const int minimum_gemini_key_length = 10;
    public const int minimum_telegram_suffix_length = 10;

    public static Result ValidateTelegramToken(string? token)
    {
        var trimmed = (token ?? string.Empty).Trim();
        if (trimmed.Length is < 20 or > maximum_secret_length)
        {
            return Result.Failure(AssistantErrors.InvalidTelegramToken);
        }

        var separator = trimmed.IndexOf(':');
        if (separator <= 0 ||
            separator == trimmed.Length - 1 ||
            trimmed.Length - separator - 1 < minimum_telegram_suffix_length ||
            !trimmed[..separator].All(char.IsAsciiDigit) ||
            trimmed.Any(char.IsWhiteSpace))
        {
            return Result.Failure(AssistantErrors.InvalidTelegramToken);
        }

        return Result.Success();
    }

    public static Result ValidateGeminiKey(string? key)
    {
        var trimmed = (key ?? string.Empty).Trim();
        if (trimmed.Length is < minimum_gemini_key_length or > maximum_secret_length ||
            trimmed.Any(character =>
                !char.IsAsciiLetterOrDigit(character) &&
                character is not ('_' or '-' or '.')))
        {
            return Result.Failure(AssistantErrors.InvalidGeminiKey);
        }

        return Result.Success();
    }

    public static string Mask(string value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var visible = trimmed.Length >= 4 ? trimmed[^4..] : trimmed;
        return "••••" + visible;
    }

    public static string Normalize(string value) => (value ?? string.Empty).Trim();

    public static byte[] Entropy(string purpose) =>
        Encoding.UTF8.GetBytes("HomeInventory.Assistant." + purpose + ".v1");
}
