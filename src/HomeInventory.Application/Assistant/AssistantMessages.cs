namespace HomeInventory.Application.Assistant;

public sealed record AssistantPhoto(
    string FileId,
    string? FileUniqueId,
    long FileSizeBytes,
    string? MimeType,
    int Width,
    int Height);

public sealed record AssistantVoice(
    string FileId,
    string? FileUniqueId,
    long FileSizeBytes,
    int DurationSeconds,
    string? MimeType);

public sealed record AssistantAudioContent(byte[] Bytes, string MimeType);

/// <summary>
/// Mensaje ya normalizado por el canal. La capa de Application no conoce los
/// tipos de Telegram; el gateway traduce su actualización a este contrato.
/// </summary>
public sealed record AssistantInboundMessage(
    long UpdateId,
    long ChatId,
    long UserId,
    string? Text = null,
    AssistantPhoto? Photo = null,
    string? CallbackData = null,
    string? UserName = null,
    string? CallbackQueryId = null,
    AssistantVoice? Voice = null)
{
    public bool HasPhoto => Photo is not null;

    public bool HasVoice => Voice is not null;

    public bool HasCallback => !string.IsNullOrWhiteSpace(CallbackData);
}

/// <summary>
/// Una opción (artículo, espacio, categoría) ocupa una fila propia para que su
/// texto se lea completo; las acciones cortas (Guardar, Cancelar, Omitir) se
/// agrupan lado a lado.
/// </summary>
public enum AssistantButtonKind
{
    Option,
    Action
}

public sealed record AssistantButton(
    string Label,
    string CallbackData,
    AssistantButtonKind Kind = AssistantButtonKind.Option);

/// <summary>
/// Respuesta neutral del orquestador. El texto usa el HTML acotado de Telegram
/// (ver <see cref="AssistantText"/>); el gateway decide cómo representarla, de
/// modo que las reglas se prueban sin llamar al servicio real.
/// </summary>
public sealed record AssistantReply(string Text)
{
    public IReadOnlyList<AssistantButton> Buttons { get; init; } = [];
}
