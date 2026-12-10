using System.Text.RegularExpressions;

namespace HomeInventory.Desktop.Services;

/// <summary>
/// Quita de un texto los secretos que pueden colarse en un mensaje de error:
/// el token del bot de Telegram (va en la URL), claves de Gemini y parámetros
/// de consulta con claves o tokens. Se aplica a todo lo que va al registro.
/// </summary>
public static partial class LogRedactor
{
    public const string hidden_value = "***";

    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var redacted_text = TelegramTokenPattern().Replace(text, $"bot{hidden_value}");
        redacted_text = GeminiKeyPattern().Replace(redacted_text, $"AIza{hidden_value}");
        redacted_text = SecretQueryPattern().Replace(redacted_text, $"$1{hidden_value}");
        return SecretHeaderPattern().Replace(redacted_text, $"$1{hidden_value}");
    }

    [GeneratedRegex(@"bot\d{5,}:[A-Za-z0-9_-]{20,}")]
    private static partial Regex TelegramTokenPattern();

    [GeneratedRegex(@"AIza[0-9A-Za-z_-]{20,}")]
    private static partial Regex GeminiKeyPattern();

    [GeneratedRegex(@"([?&](?:key|token|api_key|access_token|password)=)[^&\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex SecretQueryPattern();

    [GeneratedRegex(@"((?:x-goog-api-key|authorization)\s*[:=]\s*)\S+", RegexOptions.IgnoreCase)]
    private static partial Regex SecretHeaderPattern();
}
