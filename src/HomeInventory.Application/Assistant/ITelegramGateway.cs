using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Transporte con la Bot API de Telegram. La implementación concreta solo
/// traduce mensajes y llama a HTTPS; no conoce el inventario ni el modelo de
/// lenguaje. El token se configura al crear el gateway y nunca se registra.
/// </summary>
public interface ITelegramGateway
{
    Task<Result> DeleteWebhookAsync(
        CancellationToken cancellation_token = default);

    /// <summary>
    /// Consulta las novedades con long polling. El gateway descarta los
    /// <c>update_id</c> ya procesados y persiste el último para no repetir
    /// mensajes al reiniciar.
    /// </summary>
    Task<Result<IReadOnlyList<AssistantInboundMessage>>> GetUpdatesAsync(
        TimeSpan timeout,
        CancellationToken cancellation_token = default);

    Task<Result> SendMessageAsync(
        long chat_id,
        AssistantReply reply,
        CancellationToken cancellation_token = default);

    Task<Result> AnswerCallbackQueryAsync(
        string callback_query_id,
        string? text = null,
        CancellationToken cancellation_token = default);

    Task<Result<AssistantPhotoContent>> DownloadPhotoAsync(
        string file_id,
        CancellationToken cancellation_token = default);

    Task<Result<AssistantAudioContent>> DownloadVoiceAsync(
        string file_id,
        CancellationToken cancellation_token = default);
}
