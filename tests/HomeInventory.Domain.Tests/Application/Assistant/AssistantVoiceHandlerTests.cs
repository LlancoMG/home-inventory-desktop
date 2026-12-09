using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantVoiceHandlerTests
{
    [Fact]
    public async Task TranscribeAsync_DownloadsAndReturnsTranscript()
    {
        var gateway = new StubGateway
        {
            Voice = Result<AssistantAudioContent>.Success(
                new AssistantAudioContent([1, 2, 3], "audio/ogg"))
        };
        var model = new StubModel
        {
            Transcript = "  guardá leche en la heladera  "
        };
        var handler = new AssistantVoiceHandler(gateway, model);

        var result = await handler.TranscribeAsync(CreateVoice(15));

        Assert.True(result.IsSuccess);
        Assert.Equal("guardá leche en la heladera", result.Value);
        Assert.Equal("voice-file", gateway.RequestedFileId);
        Assert.NotNull(model.ReceivedAudio);
    }

    [Fact]
    public async Task TranscribeAsync_TooLong_FailsWithoutDownloading()
    {
        var gateway = new StubGateway();
        var model = new StubModel();
        var handler = new AssistantVoiceHandler(gateway, model);

        var result = await handler.TranscribeAsync(
            CreateVoice(AssistantVoiceHandler.maximum_duration_seconds + 1));

        Assert.True(result.IsFailure);
        Assert.Equal(AssistantErrors.VoiceTooLong.Code, result.Error!.Code);
        Assert.False(gateway.DownloadCalled);
    }

    [Fact]
    public async Task TranscribeAsync_EmptyTranscript_FailsWithHelpfulError()
    {
        var gateway = new StubGateway
        {
            Voice = Result<AssistantAudioContent>.Success(
                new AssistantAudioContent([1], "audio/ogg"))
        };
        var model = new StubModel { Transcript = "   " };
        var handler = new AssistantVoiceHandler(gateway, model);

        var result = await handler.TranscribeAsync(CreateVoice(10));

        Assert.True(result.IsFailure);
        Assert.Equal(AssistantErrors.VoiceNotUnderstood.Code, result.Error!.Code);
    }

    [Fact]
    public async Task TranscribeAsync_DownloadFailure_IsPropagated()
    {
        var gateway = new StubGateway
        {
            Voice = Result<AssistantAudioContent>.Failure(
                AssistantErrors.VoiceUnavailable)
        };
        var handler = new AssistantVoiceHandler(gateway, new StubModel());

        var result = await handler.TranscribeAsync(CreateVoice(10));

        Assert.True(result.IsFailure);
        Assert.Equal(AssistantErrors.VoiceUnavailable.Code, result.Error!.Code);
    }

    private static AssistantVoice CreateVoice(int duration_seconds) =>
        new("voice-file", "unique", 1024, duration_seconds, "audio/ogg");

    private sealed class StubGateway : ITelegramGateway
    {
        public Result<AssistantAudioContent> Voice { get; set; } =
            Result<AssistantAudioContent>.Failure(AssistantErrors.VoiceUnavailable);

        public string? RequestedFileId { get; private set; }

        public bool DownloadCalled { get; private set; }

        public Task<Result> DeleteWebhookAsync(CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<IReadOnlyList<AssistantInboundMessage>>> GetUpdatesAsync(
            TimeSpan timeout,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result> SendMessageAsync(
            long chat_id,
            AssistantReply reply,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result> AnswerCallbackQueryAsync(
            string callback_query_id,
            string? text = null,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<AssistantPhotoContent>> DownloadPhotoAsync(
            string file_id,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<AssistantAudioContent>> DownloadVoiceAsync(
            string file_id,
            CancellationToken cancellation_token = default)
        {
            DownloadCalled = true;
            RequestedFileId = file_id;
            return Task.FromResult(Voice);
        }
    }

    private sealed class StubModel : IAssistantModel
    {
        public string Transcript { get; set; } = string.Empty;

        public AssistantAudioContent? ReceivedAudio { get; private set; }

        public Task<Result<AssistantInterpretation>> InterpretAsync(
            string text,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<AssistantPhotoAnalysis>> AnalyzePhotoAsync(
            AssistantPhotoContent photo,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<AssistantMealSuggestions>> SuggestMealsAsync(
            IReadOnlyList<AssistantFoodItem> items,
            AssistantMealOptions? options = null,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<string>> TranscribeAudioAsync(
            AssistantAudioContent audio,
            CancellationToken cancellation_token = default)
        {
            ReceivedAudio = audio;
            return Task.FromResult(Result<string>.Success(Transcript));
        }
    }
}
