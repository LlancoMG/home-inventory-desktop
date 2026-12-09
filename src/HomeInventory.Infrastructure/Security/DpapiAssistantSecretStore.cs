using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Infrastructure.Security;

/// <summary>
/// Guarda el token del bot y la clave de Gemini cifrados con DPAPI en el perfil
/// del usuario actual. Los archivos no contienen texto plano y las credenciales
/// completas nunca se devuelven a la interfaz.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiAssistantSecretStore : IAssistantSecretStore
{
    public const string telegram_file_name = "assistant-telegram.token.dpapi";
    public const string gemini_file_name = "assistant-gemini.key.dpapi";

    private readonly string _telegram_path;
    private readonly string _gemini_path;

    public DpapiAssistantSecretStore(string data_directory)
    {
        if (string.IsNullOrWhiteSpace(data_directory))
        {
            throw new ArgumentException(
                "El directorio de datos es obligatorio.",
                nameof(data_directory));
        }

        var directory = Path.GetFullPath(data_directory);
        _telegram_path = Path.Combine(directory, telegram_file_name);
        _gemini_path = Path.Combine(directory, gemini_file_name);
    }

    public string TelegramPath => _telegram_path;

    public string GeminiPath => _gemini_path;

    public async Task<AssistantSecretStatus> GetStatusAsync(
        CancellationToken cancellation_token = default)
    {
        var token = await GetTelegramTokenAsync(cancellation_token);
        var key = await GetGeminiKeyAsync(cancellation_token);
        return new AssistantSecretStatus(
            token is not null,
            key is not null,
            token is null ? null : AssistantSecretRules.Mask(token),
            key is null ? null : AssistantSecretRules.Mask(key));
    }

    public async Task<string?> GetTelegramTokenAsync(
        CancellationToken cancellation_token = default) =>
        await ReadSecretAsync(_telegram_path, "telegram", cancellation_token);

    public async Task<string?> GetGeminiKeyAsync(
        CancellationToken cancellation_token = default) =>
        await ReadSecretAsync(_gemini_path, "gemini", cancellation_token);

    public async Task<Result> SaveTelegramTokenAsync(
        string token,
        CancellationToken cancellation_token = default)
    {
        var validation = AssistantSecretRules.ValidateTelegramToken(token);
        if (validation.IsFailure)
        {
            return validation;
        }

        return await WriteSecretAsync(
            _telegram_path,
            AssistantSecretRules.Normalize(token),
            "telegram",
            cancellation_token);
    }

    public async Task<Result> SaveGeminiKeyAsync(
        string key,
        CancellationToken cancellation_token = default)
    {
        var validation = AssistantSecretRules.ValidateGeminiKey(key);
        if (validation.IsFailure)
        {
            return validation;
        }

        return await WriteSecretAsync(
            _gemini_path,
            AssistantSecretRules.Normalize(key),
            "gemini",
            cancellation_token);
    }

    public Task<Result> DeleteTelegramTokenAsync(
        CancellationToken cancellation_token = default) =>
        DeleteSecretAsync(_telegram_path);

    public Task<Result> DeleteGeminiKeyAsync(
        CancellationToken cancellation_token = default) =>
        DeleteSecretAsync(_gemini_path);

    private static async Task<string?> ReadSecretAsync(
        string path,
        string purpose,
        CancellationToken cancellation_token)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var protected_bytes = await File.ReadAllBytesAsync(
                path,
                cancellation_token);
            if (protected_bytes.Length == 0)
            {
                return null;
            }

            var entropy = AssistantSecretRules.Entropy(purpose);
            var plain_bytes = ProtectedData.Unprotect(
                protected_bytes,
                entropy,
                DataProtectionScope.CurrentUser);
            var value = Encoding.UTF8.GetString(plain_bytes);
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
        catch (CryptographicException)
        {
            // Un archivo de otra cuenta o corrupto equivale a no tener secreto.
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<Result> WriteSecretAsync(
        string path,
        string value,
        string purpose,
        CancellationToken cancellation_token)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var plain_bytes = Encoding.UTF8.GetBytes(value);
            var protected_bytes = ProtectedData.Protect(
                plain_bytes,
                AssistantSecretRules.Entropy(purpose),
                DataProtectionScope.CurrentUser);
            var temporary_path = path + ".tmp";
            await File.WriteAllBytesAsync(
                temporary_path,
                protected_bytes,
                cancellation_token);
            File.Move(temporary_path, path, overwrite: true);
            return Result.Success();
        }
        catch (CryptographicException)
        {
            return Result.Failure(AssistantErrors.SettingsUnavailable);
        }
        catch (IOException)
        {
            return Result.Failure(AssistantErrors.SettingsUnavailable);
        }
        catch (UnauthorizedAccessException)
        {
            return Result.Failure(AssistantErrors.SettingsUnavailable);
        }
    }

    private static Task<Result> DeleteSecretAsync(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return Task.FromResult(Result.Success());
        }
        catch (IOException)
        {
            return Task.FromResult(Result.Failure(AssistantErrors.SettingsUnavailable));
        }
        catch (UnauthorizedAccessException)
        {
            return Task.FromResult(Result.Failure(AssistantErrors.SettingsUnavailable));
        }
    }
}
