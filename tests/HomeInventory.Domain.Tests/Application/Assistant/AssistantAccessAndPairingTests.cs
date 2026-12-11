using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantAccessAndPairingTests
{
    private static readonly DateTimeOffset test_now =
        new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Initialize_LoadsPersistedChatsAndPreferences()
    {
        var chat = CreateChat(100, 200);
        var store = new FakeAccessStore
        {
            Settings = new AssistantAccessSettings(true, true, "gemini-2.5-pro", [chat])
        };
        var access = new AssistantAccessService(store);

        await access.InitializeAsync();

        Assert.True(access.IsEnabled);
        Assert.True(access.AllowGroups);
        Assert.Equal("gemini-2.5-pro", access.Model);
        Assert.Same(chat, access.Find(100));
        Assert.True(access.IsAuthorized(100, 200));
        Assert.False(access.IsAuthorized(100, 201));
    }

    [Fact]
    public async Task Initialize_DropsInvalidAndDuplicateChats()
    {
        var first = CreateChat(100, 200, added_at: test_now);
        var duplicate = CreateChat(100, 201, added_at: test_now.AddMinutes(1));
        var invalid = new AssistantChatAccess(0, 0, null, Guid.Empty, false, test_now);
        var store = new FakeAccessStore
        {
            Settings = new AssistantAccessSettings(
                true,
                false,
                "modelo",
                [first, duplicate, invalid])
        };
        var access = new AssistantAccessService(store);

        await access.InitializeAsync();

        var chat = Assert.Single(access.Chats);
        Assert.Equal(100, chat.ChatId);
        Assert.Equal(201, chat.UserId);
    }

    [Fact]
    public async Task SetEnabled_PersistsChange()
    {
        var store = new FakeAccessStore();
        var access = new AssistantAccessService(store);
        await access.InitializeAsync();

        var result = await access.SetEnabledAsync(true);

        Assert.True(result.IsSuccess);
        Assert.True(access.IsEnabled);
        Assert.True(store.Settings.Enabled);
        Assert.Equal(1, store.Saves);
    }

    [Fact]
    public async Task FailedSave_RevertsInMemoryState()
    {
        var store = new FakeAccessStore { FailSaves = true };
        var access = new AssistantAccessService(store);
        await access.InitializeAsync();

        var result = await access.SetEnabledAsync(true);

        Assert.True(result.IsFailure);
        Assert.False(access.IsEnabled);
    }

    [Theory]
    [InlineData("")]
    [InlineData("modelo con espacios")]
    [InlineData("modelo/con/barra")]
    public async Task SetModel_Invalid_ReturnsValidationError(string model)
    {
        var store = new FakeAccessStore();
        var access = new AssistantAccessService(store);
        await access.InitializeAsync();

        var result = await access.SetModelAsync(model);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.InvalidModelName", result.Error!.Code);
        Assert.Equal(0, store.Saves);
    }

    [Fact]
    public async Task AuthorizeChat_ReplacesSameChatAndRevokeRemovesIt()
    {
        var store = new FakeAccessStore();
        var access = new AssistantAccessService(store);
        await access.InitializeAsync();
        var first = CreateChat(100, 200, added_at: test_now);
        var second = CreateChat(100, 201, added_at: test_now.AddMinutes(1));
        var other = CreateChat(300, 400, added_at: test_now.AddMinutes(2));

        Assert.True((await access.AuthorizeChatAsync(first)).IsSuccess);
        Assert.True((await access.AuthorizeChatAsync(other)).IsSuccess);
        Assert.True((await access.AuthorizeChatAsync(second)).IsSuccess);

        Assert.Equal(2, access.Chats.Count);
        Assert.Equal(201, access.Find(100)!.UserId);

        var revoked = await access.RevokeChatAsync(100);

        Assert.True(revoked.IsSuccess);
        Assert.Null(access.Find(100));
        Assert.NotNull(access.Find(300));
    }

    [Fact]
    public async Task MarkNotificationsSent_OnlyAdvancesCursor()
    {
        var store = new FakeAccessStore();
        var access = new AssistantAccessService(store);
        await access.InitializeAsync();
        Assert.True((await access.AuthorizeChatAsync(CreateChat(100, 200))).IsSuccess);
        var first = test_now.AddMinutes(5);

        var advanced = await access.MarkNotificationsSentAsync(100, first);
        var backwards = await access.MarkNotificationsSentAsync(100, test_now);

        Assert.True(advanced.IsSuccess);
        Assert.True(backwards.IsSuccess);
        Assert.Equal(first, access.Find(100)!.LastNotificationAtUtc);
    }

    [Fact]
    public void GenerateCode_ReturnsSixDigitsAndTenMinuteLifetime()
    {
        var pairing = new AssistantPairingService();
        var user_id = Guid.NewGuid();

        var code = pairing.GenerateCode(user_id, test_now);

        Assert.Equal(6, code.Length);
        Assert.All(code, character => Assert.True(char.IsAsciiDigit(character)));
        Assert.Equal(test_now.Add(AssistantPairingService.code_lifetime), pairing.ExpiresAt);
    }

    [Fact]
    public void Redeem_ValidCode_ReturnsLinkedUserAndConsumesIt()
    {
        var pairing = new AssistantPairingService();
        var user_id = Guid.NewGuid();
        var code = pairing.GenerateCode(user_id, test_now);

        var first = pairing.Redeem(100, 200, code, test_now.AddMinutes(1));
        var second = pairing.Redeem(100, 200, code, test_now.AddMinutes(2));

        Assert.True(first.IsSuccess);
        Assert.Equal(user_id, first.Value);
        Assert.True(second.IsFailure);
        Assert.Equal("Assistant.PairingUsed", second.Error!.Code);
    }

    [Fact]
    public void Redeem_WrongExpiredOrMissingCode_ReturnsStableError()
    {
        var pairing = new AssistantPairingService();
        var user_id = Guid.NewGuid();
        var code = pairing.GenerateCode(user_id, test_now);

        var wrong = pairing.Redeem(100, 200, "000000", test_now);
        var missing = pairing.Redeem(100, 200, null, test_now);
        var expired = pairing.Redeem(
            100,
            200,
            code,
            test_now.Add(AssistantPairingService.code_lifetime));

        Assert.Equal("Assistant.PairingInvalid", wrong.Error!.Code);
        Assert.Equal("Assistant.PairingInvalid", missing.Error!.Code);
        Assert.Equal("Assistant.PairingExpired", expired.Error!.Code);
    }

    [Fact]
    public void Redeem_AfterFiveAttempts_IsRateLimitedAndRecovers()
    {
        var pairing = new AssistantPairingService();
        var code = pairing.GenerateCode(Guid.NewGuid(), test_now);

        for (var index = 0; index < AssistantPairingService.maximum_attempts; index++)
        {
            var attempt = pairing.Redeem(100, 200, "000000", test_now);
            Assert.Equal("Assistant.PairingInvalid", attempt.Error!.Code);
        }

        var limited = pairing.Redeem(100, 200, code, test_now);
        var after_window = pairing.Redeem(
            100,
            200,
            code,
            test_now.Add(AssistantPairingService.attempt_window));

        Assert.Equal("Assistant.PairingRateLimited", limited.Error!.Code);
        Assert.True(after_window.IsSuccess);
    }

    [Fact]
    public void RevokeCode_InvalidatesGeneratedCode()
    {
        var pairing = new AssistantPairingService();
        var code = pairing.GenerateCode(Guid.NewGuid(), test_now);

        pairing.RevokeCode();
        var result = pairing.Redeem(100, 200, code, test_now);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.PairingInvalid", result.Error!.Code);
        Assert.Null(pairing.ExpiresAt);
    }

    [Fact]
    public void GenerateCode_EmptyUser_Throws()
    {
        var pairing = new AssistantPairingService();

        Assert.Throws<ArgumentException>(
            () => pairing.GenerateCode(Guid.Empty, test_now));
    }

    private static AssistantChatAccess CreateChat(
        long chat_id,
        long user_id,
        DateTimeOffset? added_at = null) =>
        new(
            chat_id,
            user_id,
            $"Usuario {user_id}",
            Guid.NewGuid(),
            chat_id < 0,
            added_at ?? test_now);

    private sealed class FakeAccessStore : IAssistantAccessStore
    {
        public AssistantAccessSettings Settings { get; set; } =
            AssistantAccessSettings.Default;

        public int Saves { get; private set; }

        public bool FailSaves { get; set; }

        public Task<AssistantAccessSettings> LoadAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Settings);

        public Task<Result> SaveAsync(
            AssistantAccessSettings settings,
            CancellationToken cancellation_token = default)
        {
            if (FailSaves)
            {
                return Task.FromResult(
                    Result.Failure(AssistantErrors.SettingsUnavailable));
            }

            Settings = settings;
            Saves++;
            return Task.FromResult(Result.Success());
        }
    }
}
