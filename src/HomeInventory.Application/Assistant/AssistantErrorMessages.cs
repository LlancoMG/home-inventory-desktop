using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Convierte los errores en mensajes claros para el chat: qué pasó y qué se
/// puede hacer. Nunca muestra detalles técnicos ni secretos.
/// </summary>
public static class AssistantErrorMessages
{
    public const string retry_hint = "Probá de nuevo en un momento o enviá /ayuda.";

    public static string Describe(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Code switch
        {
            "AssistantModel.Unavailable" => Build(
                "📡",
                "Sin conexión con el asistente",
                "No pude conectarme a Gemini. Puede que la computadora donde está abierta la app no tenga internet.",
                "Revisá la conexión y volvé a intentar."),
            "AssistantModel.Timeout" => Build(
                "⏳",
                "La respuesta tardó demasiado",
                "La conexión está lenta o Gemini no respondió a tiempo.",
                "Probá de nuevo en un momento."),
            "AssistantModel.RateLimited" or "Telegram.RateLimited" => Build(
                "🚦",
                "Demasiados pedidos seguidos",
                "El servicio pidió esperar antes de seguir.",
                "Esperá un minuto y volvé a intentar."),
            "AssistantModel.Unauthorized" => Build(
                "🔑",
                "La clave de Gemini no es válida",
                "Fue revocada o está mal cargada.",
                "Revisala en la app: Preferencias › Asistente."),
            "AssistantModel.ModelNotFound" => Build(
                "🧩",
                "El modelo de Gemini no está disponible",
                "El modelo configurado ya no existe o no está habilitado para tu clave.",
                "Revisá Preferencias › Asistente en la app."),
            "AssistantModel.InvalidResponse" => Build(
                "🤔",
                "No entendí la respuesta del asistente",
                "Gemini devolvió algo que no pude interpretar.",
                "Probá de nuevo o escribilo de otra forma."),
            "Telegram.Unavailable" or "Telegram.InvalidResponse" or "Assistant.VoiceUnavailable" => Build(
                "📡",
                "Problema de conexión con Telegram",
                "No pude descargar el archivo o la conexión se cortó.",
                "Revisá la conexión y volvé a enviarlo."),
            _ => error.Type switch
            {
                ErrorType.Validation or ErrorType.Conflict or ErrorType.NotFound =>
                    AssistantText.Warning(error.Message),
                ErrorType.Unavailable => Build(
                    "📡",
                    "Servicio no disponible",
                    error.Message,
                    retry_hint),
                ErrorType.Unauthorized => Build(
                    "🔒",
                    "No tengo permiso para hacer eso",
                    error.Message,
                    "Revisá la cuenta vinculada en Preferencias › Asistente."),
                _ => Build(
                    AssistantText.icon_warning,
                    "No pude completar la operación",
                    error.Message,
                    retry_hint)
            }
        };
    }

    /// <summary>Mensaje para un fallo inesperado (excepción) mientras se atendía el pedido.</summary>
    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception is HttpRequestException or IOException or TimeoutException
            || exception.InnerException is HttpRequestException or IOException
            ? Describe(AssistantModelErrors.Unavailable)
            : Build(
                AssistantText.icon_warning,
                "Algo salió mal",
                "Ocurrió un error inesperado y no se guardó ningún cambio.",
                retry_hint);
    }

    private static string Build(string icon, string title, string detail, string hint) =>
        $"{AssistantText.Title(icon, title)}\n{AssistantText.Escape(detail)}\n{AssistantText.Hint(hint)}";
}
