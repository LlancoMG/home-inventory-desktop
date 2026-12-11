using HomeInventory.Application.Assistant;
using HomeInventory.Infrastructure.Assistant;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class JsonAssistantAccessStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "home-inventory-assistant-access",
        Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(
        _directory,
        JsonAssistantAccessStore.file_name);

    [Fact]
    public async Task Load_MissingFile_ReturnsDefaults()
    {
        var store = new JsonAssistantAccessStore(_directory);

        var settings = await store.LoadAsync();

        Assert.False(settings.Enabled);
        Assert.False(settings.AllowGroups);
        Assert.Equal(AssistantAccessSettings.default_model, settings.Model);
        Assert.Empty(settings.Chats);
    }

    [Fact]
    public async Task SaveAndLoad_RoundTripsPreferencesAndChats()
    {
        var store = new JsonAssistantAccessStore(_directory);
        var chat = new AssistantChatAccess(
            100,
            200,
            "Ana",
            Guid.NewGuid(),
            IsGroup: false,
            new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero))
        {
            LastSummaryDate = new DateOnly(2026, 12, 5),
            LastNotificationAtUtc = new DateTimeOffset(2026, 12, 6, 14, 0, 0, TimeSpan.Zero)
        };
        var settings = new AssistantAccessSettings(
            true,
            true,
            "gemini-2.5-pro",
            [chat]);

        var saved = await store.SaveAsync(settings);
        var loaded = await store.LoadAsync();

        Assert.True(saved.IsSuccess);
        Assert.True(loaded.Enabled);
        Assert.True(loaded.AllowGroups);
        Assert.Equal("gemini-2.5-pro", loaded.Model);
        var restored = Assert.Single(loaded.Chats);
        Assert.Equal(100, restored.ChatId);
        Assert.Equal(200, restored.UserId);
        Assert.Equal("Ana", restored.DisplayName);
        Assert.Equal(chat.LinkedUserId, restored.LinkedUserId);
        Assert.Equal(chat.LastSummaryDate, restored.LastSummaryDate);
        Assert.Equal(chat.LastNotificationAtUtc, restored.LastNotificationAtUtc);
    }

    [Fact]
    public async Task Load_InvalidJson_ReturnsDefaults()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ esto no es json");
        var store = new JsonAssistantAccessStore(_directory);

        var settings = await store.LoadAsync();

        Assert.False(settings.Enabled);
        Assert.Empty(settings.Chats);
    }

    [Fact]
    public async Task Save_NormalizesInvalidModelAndDuplicateChats()
    {
        var store = new JsonAssistantAccessStore(_directory);
        var user_id = Guid.NewGuid();
        var first = new AssistantChatAccess(
            100,
            200,
            "Ana",
            user_id,
            false,
            new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero));
        var duplicate = first with
        {
            UserId = 201,
            AddedAt = first.AddedAt.AddMinutes(1)
        };
        var invalid = new AssistantChatAccess(
            0,
            0,
            null,
            Guid.Empty,
            false,
            first.AddedAt);

        await store.SaveAsync(new AssistantAccessSettings(
            true,
            false,
            "modelo con espacios",
            [first, duplicate, invalid]));
        var loaded = await store.LoadAsync();

        Assert.Equal(AssistantAccessSettings.default_model, loaded.Model);
        var chat = Assert.Single(loaded.Chats);
        Assert.Equal(201, chat.UserId);
    }

    [Fact]
    public async Task Save_OverwritesPreviousFileAtomically()
    {
        var store = new JsonAssistantAccessStore(_directory);
        await store.SaveAsync(AssistantAccessSettings.Default);
        await store.SaveAsync(AssistantAccessSettings.Default with
        {
            Enabled = true,
            Model = "gemini-2.5-flash"
        });

        var loaded = await store.LoadAsync();

        Assert.True(loaded.Enabled);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
