using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantGuardAndRateLimiterTests
{
    private static readonly DateTimeOffset test_now =
        new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Guard_DisabledAssistant_IgnoresEverything()
    {
        var (guard, access, _) = await CreateGuardAsync(enabled: false);

        var result = await guard.EvaluateAsync(
            CreateMessage(100, 200, "hola"),
            test_now);

        Assert.Equal(AssistantGuardOutcome.Ignored, result.Outcome);
        Assert.Null(access.Find(100));
    }

    [Fact]
    public async Task Guard_UnknownChatWithoutCode_IsIgnored()
    {
        var (guard, _, _) = await CreateGuardAsync();

        var result = await guard.EvaluateAsync(
            CreateMessage(100, 200, "hola"),
            test_now);

        Assert.Equal(AssistantGuardOutcome.Ignored, result.Outcome);
    }

    [Fact]
    public async Task Guard_ValidPairingCode_AuthorizesChat()
    {
        var (guard, access, pairing) = await CreateGuardAsync();
        var linked_user_id = Guid.NewGuid();
        var code = pairing.GenerateCode(linked_user_id, test_now);

        var result = await guard.EvaluateAsync(
            CreateMessage(100, 200, $"/vincular {code}", user_name: "Ana"),
            test_now);

        Assert.Equal(AssistantGuardOutcome.Paired, result.Outcome);
        Assert.True(result.ShouldRespond);
        var chat = access.Find(100);
        Assert.NotNull(chat);
        Assert.Equal(linked_user_id, chat.LinkedUserId);
        Assert.Equal("Ana", chat.DisplayName);
    }

    [Fact]
    public async Task Guard_BareSixDigitCode_AlsoPairs()
    {
        var (guard, access, pairing) = await CreateGuardAsync();
        var code = pairing.GenerateCode(Guid.NewGuid(), test_now);

        var result = await guard.EvaluateAsync(
            CreateMessage(100, 200, code),
            test_now);

        Assert.Equal(AssistantGuardOutcome.Paired, result.Outcome);
        Assert.NotNull(access.Find(100));
    }

    [Fact]
    public async Task Guard_WrongPairingCode_IsRejected()
    {
        var (guard, access, pairing) = await CreateGuardAsync();
        pairing.GenerateCode(Guid.NewGuid(), test_now);

        var result = await guard.EvaluateAsync(
            CreateMessage(100, 200, "/vincular 000000"),
            test_now);

        Assert.Equal(AssistantGuardOutcome.Rejected, result.Outcome);
        Assert.Null(access.Find(100));
    }

    [Fact]
    public async Task Guard_AuthorizedPrivateChat_IsAllowed()
    {
        var (guard, access, _) = await CreateGuardAsync();
        await access.AuthorizeChatAsync(CreateChat(100, 200));

        var result = await guard.EvaluateAsync(
            CreateMessage(100, 200, "hola"),
            test_now);

        Assert.Equal(AssistantGuardOutcome.Allowed, result.Outcome);
        Assert.Equal(100, result.Access!.ChatId);
    }

    [Fact]
    public async Task Guard_AuthorizedChatWithOtherUser_IsIgnored()
    {
        var (guard, access, _) = await CreateGuardAsync();
        await access.AuthorizeChatAsync(CreateChat(100, 200));

        var result = await guard.EvaluateAsync(
            CreateMessage(100, 999, "hola"),
            test_now);

        Assert.Equal(AssistantGuardOutcome.Ignored, result.Outcome);
    }

    [Fact]
    public async Task Guard_GroupDisabled_IsRejected()
    {
        var (guard, access, _) = await CreateGuardAsync();
        await access.AuthorizeChatAsync(CreateChat(-100, 200));

        var result = await guard.EvaluateAsync(
            CreateMessage(-100, 200, "hola @bot"),
            test_now);

        Assert.Equal(AssistantGuardOutcome.Rejected, result.Outcome);
        Assert.Contains("grupos", result.Message);
    }

    [Fact]
    public async Task Guard_GroupEnabled_RequiresMention()
    {
        var (guard, access, _) = await CreateGuardAsync();
        await access.SetAllowGroupsAsync(true);
        await access.AuthorizeChatAsync(CreateChat(-100, 200));

        var without_mention = await guard.EvaluateAsync(
            CreateMessage(-100, 200, "hola"),
            test_now);
        var with_mention = await guard.EvaluateAsync(
            CreateMessage(-100, 200, "hola @MiBot"),
            test_now);

        Assert.Equal(AssistantGuardOutcome.Ignored, without_mention.Outcome);
        Assert.Equal(AssistantGuardOutcome.Allowed, with_mention.Outcome);
    }

    [Fact]
    public async Task Guard_AfterMessageLimit_IsRateLimited()
    {
        var (guard, access, _) = await CreateGuardAsync();
        await access.AuthorizeChatAsync(CreateChat(100, 200));

        for (var index = 0; index < AssistantRateLimiter.messages_per_minute; index++)
        {
            var allowed = await guard.EvaluateAsync(
                CreateMessage(100, 200, "hola"),
                test_now);
            Assert.Equal(AssistantGuardOutcome.Allowed, allowed.Outcome);
        }

        var limited = await guard.EvaluateAsync(
            CreateMessage(100, 200, "hola"),
            test_now);

        Assert.Equal(AssistantGuardOutcome.RateLimited, limited.Outcome);
        Assert.Contains("demasiados mensajes", limited.Message);
    }

    [Fact]
    public void RateLimiter_ResetsMinuteWindow()
    {
        var limiter = new AssistantRateLimiter();
        for (var index = 0; index < AssistantRateLimiter.messages_per_minute; index++)
        {
            Assert.True(limiter.Check(200, false, test_now).Allowed);
        }

        var limited = limiter.Check(200, false, test_now);
        var after_minute = limiter.Check(200, false, test_now.AddMinutes(1));

        Assert.False(limited.Allowed);
        Assert.True(after_minute.Allowed);
    }

    [Fact]
    public void RateLimiter_EnforcesDailyMessagesAndResetsNextDay()
    {
        var limiter = new AssistantRateLimiter();
        for (var index = 0; index < AssistantRateLimiter.messages_per_day; index++)
        {
            var at = test_now.AddSeconds(index * 4);
            Assert.True(limiter.Check(200, false, at).Allowed);
        }

        var limited = limiter.Check(
            200,
            false,
            test_now.AddSeconds(AssistantRateLimiter.messages_per_day * 4));
        var next_day = limiter.Check(
            200,
            false,
            new DateTimeOffset(2026, 12, 7, 0, 1, 0, TimeSpan.Zero));

        Assert.False(limited.Allowed);
        Assert.Contains("200", limited.Message);
        Assert.True(next_day.Allowed);
    }

    [Fact]
    public void RateLimiter_EnforcesPhotoLimitWithoutBlockingText()
    {
        var limiter = new AssistantRateLimiter();
        for (var index = 0; index < AssistantRateLimiter.photos_per_day; index++)
        {
            var at = test_now.AddSeconds(index * 4);
            Assert.True(limiter.Check(200, true, at).Allowed);
        }

        var at_photo_limit = test_now.AddSeconds(
            AssistantRateLimiter.photos_per_day * 4);
        var photo = limiter.Check(200, true, at_photo_limit);
        var text = limiter.Check(200, false, at_photo_limit);

        Assert.False(photo.Allowed);
        Assert.Contains("10 fotos", photo.Message);
        Assert.True(text.Allowed);
    }

    [Fact]
    public void RateLimiter_EnforcesAudioLimitWithoutBlockingText()
    {
        var limiter = new AssistantRateLimiter();
        for (var index = 0; index < AssistantRateLimiter.audios_per_day; index++)
        {
            var at = test_now.AddSeconds(index * 4);
            Assert.True(limiter.Check(200, false, at, true).Allowed);
        }

        var at_audio_limit = test_now.AddSeconds(
            AssistantRateLimiter.audios_per_day * 4);
        var audio = limiter.Check(200, false, at_audio_limit, true);
        var text = limiter.Check(200, false, at_audio_limit);

        Assert.False(audio.Allowed);
        Assert.Contains("10 notas de voz", audio.Message);
        Assert.True(text.Allowed);
    }

    [Fact]
    public void RateLimiter_IsPerUser()
    {
        var limiter = new AssistantRateLimiter();
        for (var index = 0; index < AssistantRateLimiter.messages_per_minute; index++)
        {
            limiter.Check(200, false, test_now);
        }

        Assert.False(limiter.Check(200, false, test_now).Allowed);
        Assert.True(limiter.Check(201, false, test_now).Allowed);
    }

    private static async Task<(
        AssistantMessageGuard Guard,
        AssistantAccessService Access,
        AssistantPairingService Pairing)> CreateGuardAsync(bool enabled = true)
    {
        var store = new FakeAccessStore
        {
            Settings = new AssistantAccessSettings(
                enabled,
                false,
                AssistantAccessSettings.default_model,
                [])
        };
        var access = new AssistantAccessService(store);
        await access.InitializeAsync();
        var pairing = new AssistantPairingService();
        return (
            new AssistantMessageGuard(access, pairing, new AssistantRateLimiter()),
            access,
            pairing);
    }

    private static AssistantInboundMessage CreateMessage(
        long chat_id,
        long user_id,
        string text,
        string? user_name = null) =>
        new(
            1,
            chat_id,
            user_id,
            Text: text,
            UserName: user_name);

    private static AssistantChatAccess CreateChat(long chat_id, long user_id) =>
        new(
            chat_id,
            user_id,
            "Usuario",
            Guid.NewGuid(),
            chat_id < 0,
            test_now);

    private sealed class FakeAccessStore : IAssistantAccessStore
    {
        public AssistantAccessSettings Settings { get; set; } =
            AssistantAccessSettings.Default;

        public Task<AssistantAccessSettings> LoadAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Settings);

        public Task<Result> SaveAsync(
            AssistantAccessSettings settings,
            CancellationToken cancellation_token = default)
        {
            Settings = settings;
            return Task.FromResult(Result.Success());
        }
    }
}
