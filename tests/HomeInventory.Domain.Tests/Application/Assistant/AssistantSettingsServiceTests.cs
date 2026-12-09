using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantSettingsServiceTests
{
    private static readonly DateTimeOffset test_now =
        new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Get_ReturnsMaskedSecretsAndAccessState()
    {
        var secrets = new FakeSecretStore
        {
            TelegramToken = "123456789:ABCDEFGHIJKLMNOPQRSTUVWXYZ",
            GeminiKey = "AIzaSyA1234567890"
        };
        var access = await CreateAccessAsync(enabled: true);
        var service = new AssistantSettingsService(
            secrets,
            access,
            new AssistantPairingService());

        var settings = await service.GetAsync();

        Assert.True(settings.HasTelegramToken);
        Assert.True(settings.HasGeminiKey);
        Assert.Equal("••••WXYZ", settings.TelegramTokenMask);
        Assert.Equal("••••7890", settings.GeminiKeyMask);
        Assert.True(settings.IsReady);
    }

    [Fact]
    public async Task IsReady_RequiresEnabledAndBothCredentials()
    {
        var secrets = new FakeSecretStore
        {
            TelegramToken = "123456789:ABCDEFGHIJKLMNOPQRSTUVWXYZ"
        };
        var access = await CreateAccessAsync(enabled: false);
        var service = new AssistantSettingsService(
            secrets,
            access,
            new AssistantPairingService());

        var settings = await service.GetAsync();

        Assert.False(settings.IsReady);
        Assert.False(settings.HasGeminiKey);
    }

    [Theory]
    [InlineData("sin-dos-puntos")]
    [InlineData("123: corto")]
    public async Task SetTelegramToken_Invalid_ReturnsValidationError(string token)
    {
        var secrets = new FakeSecretStore();
        var service = new AssistantSettingsService(
            secrets,
            await CreateAccessAsync(),
            new AssistantPairingService());

        var result = await service.SetTelegramTokenAsync(token);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.InvalidTelegramToken", result.Error!.Code);
        Assert.Equal(0, secrets.Saves);
    }

    [Fact]
    public async Task SetTelegramToken_Valid_SavesAndEmptyDeletes()
    {
        var secrets = new FakeSecretStore();
        var service = new AssistantSettingsService(
            secrets,
            await CreateAccessAsync(),
            new AssistantPairingService());
        const string token = "123456789:ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        var saved = await service.SetTelegramTokenAsync(token);
        Assert.True(saved.IsSuccess);
        Assert.Equal(token, secrets.TelegramToken);

        var deleted = await service.SetTelegramTokenAsync(null);
        Assert.True(deleted.IsSuccess);
        Assert.Null(secrets.TelegramToken);
        Assert.Equal(1, secrets.Saves);
        Assert.Equal(1, secrets.Deletes);
    }

    [Theory]
    [InlineData("corta")]
    [InlineData("clave con espacios")]
    public async Task SetGeminiKey_Invalid_ReturnsValidationError(string key)
    {
        var secrets = new FakeSecretStore();
        var service = new AssistantSettingsService(
            secrets,
            await CreateAccessAsync(),
            new AssistantPairingService());

        var result = await service.SetGeminiKeyAsync(key);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.InvalidGeminiKey", result.Error!.Code);
    }

    [Fact]
    public async Task SetGeminiKey_Valid_Saves()
    {
        var secrets = new FakeSecretStore();
        var service = new AssistantSettingsService(
            secrets,
            await CreateAccessAsync(),
            new AssistantPairingService());

        var result = await service.SetGeminiKeyAsync("AIzaSyA1234567890");

        Assert.True(result.IsSuccess);
        Assert.Equal("AIzaSyA1234567890", secrets.GeminiKey);
    }

    [Fact]
    public async Task Preferences_DelegateToAccessService()
    {
        var access = await CreateAccessAsync();
        var service = new AssistantSettingsService(
            new FakeSecretStore(),
            access,
            new AssistantPairingService());

        Assert.True((await service.SetEnabledAsync(true)).IsSuccess);
        Assert.True((await service.SetAllowGroupsAsync(true)).IsSuccess);
        Assert.True((await service.SetModelAsync("gemini-2.5-pro")).IsSuccess);

        Assert.True(access.IsEnabled);
        Assert.True(access.AllowGroups);
        Assert.Equal("gemini-2.5-pro", access.Model);
    }

    [Fact]
    public async Task PairingCode_IsGeneratedAndCanBeRevoked()
    {
        var pairing = new AssistantPairingService();
        var service = new AssistantSettingsService(
            new FakeSecretStore(),
            await CreateAccessAsync(),
            pairing);
        var user_id = Guid.NewGuid();

        var code = service.GeneratePairingCode(user_id, test_now);
        var redeemed = pairing.Redeem(100, 200, code, test_now);
        service.RevokePairingCode();
        var after_revoke = pairing.Redeem(300, 400, code, test_now);

        Assert.True(redeemed.IsSuccess);
        Assert.Equal(user_id, redeemed.Value);
        Assert.True(after_revoke.IsFailure);
    }

    private static async Task<AssistantAccessService> CreateAccessAsync(
        bool enabled = true)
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
        return access;
    }

    private sealed class FakeSecretStore : IAssistantSecretStore
    {
        public string? TelegramToken { get; set; }

        public string? GeminiKey { get; set; }

        public int Saves { get; private set; }

        public int Deletes { get; private set; }

        public Task<AssistantSecretStatus> GetStatusAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(new AssistantSecretStatus(
                TelegramToken is not null,
                GeminiKey is not null,
                TelegramToken is null
                    ? null
                    : AssistantSecretRules.Mask(TelegramToken),
                GeminiKey is null
                    ? null
                    : AssistantSecretRules.Mask(GeminiKey)));

        public Task<string?> GetTelegramTokenAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(TelegramToken);

        public Task<string?> GetGeminiKeyAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(GeminiKey);

        public Task<Result> SaveTelegramTokenAsync(
            string token,
            CancellationToken cancellation_token = default)
        {
            TelegramToken = token.Trim();
            Saves++;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> SaveGeminiKeyAsync(
            string key,
            CancellationToken cancellation_token = default)
        {
            GeminiKey = key.Trim();
            Saves++;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> DeleteTelegramTokenAsync(
            CancellationToken cancellation_token = default)
        {
            TelegramToken = null;
            Deletes++;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> DeleteGeminiKeyAsync(
            CancellationToken cancellation_token = default)
        {
            GeminiKey = null;
            Deletes++;
            return Task.FromResult(Result.Success());
        }
    }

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
