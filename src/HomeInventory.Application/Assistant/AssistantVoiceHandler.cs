using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Descarga la nota de voz de Telegram y la transcribe con el modelo. La
/// transcripción se devuelve como texto para que el orquestador la procese con
/// exactamente el mismo flujo que un mensaje escrito.
/// </summary>
public sealed class AssistantVoiceHandler
{
    public const int maximum_duration_seconds = 60;
    public const int maximum_transcript_length = 4000;

    private readonly ITelegramGateway _gateway;
    private readonly IAssistantModel _model;

    public AssistantVoiceHandler(
        ITelegramGateway gateway,
        IAssistantModel model)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _model = model ?? throw new ArgumentNullException(nameof(model));
    }

    public async Task<Result<string>> TranscribeAsync(
        AssistantVoice voice,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(voice);

        if (voice.DurationSeconds > maximum_duration_seconds)
        {
            return Result<string>.Failure(AssistantErrors.VoiceTooLong);
        }

        var download = await _gateway.DownloadVoiceAsync(
            voice.FileId,
            cancellation_token);
        if (download.IsFailure)
        {
            return Result<string>.Failure(download.Error!);
        }

        if (download.Value!.Bytes.Length == 0)
        {
            return Result<string>.Failure(AssistantErrors.VoiceNotUnderstood);
        }

        var transcription = await _model.TranscribeAudioAsync(
            download.Value,
            cancellation_token);
        if (transcription.IsFailure)
        {
            return Result<string>.Failure(transcription.Error!);
        }

        var text = (transcription.Value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return Result<string>.Failure(AssistantErrors.VoiceNotUnderstood);
        }

        return Result<string>.Success(
            text.Length <= maximum_transcript_length
                ? text
                : text[..maximum_transcript_length].TrimEnd());
    }
}
