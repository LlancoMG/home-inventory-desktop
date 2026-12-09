using System.Text;
using HomeInventory.Infrastructure.Security;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class DpapiAssistantSecretStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "home-inventory-assistant-secrets",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SaveAndGetTelegramToken_RoundTripsAndMasks()
    {
        var store = new DpapiAssistantSecretStore(_directory);
        const string token = "123456789:ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        var saved = await store.SaveTelegramTokenAsync(token);
        var value = await store.GetTelegramTokenAsync();
        var status = await store.GetStatusAsync();

        Assert.True(saved.IsSuccess);
        Assert.Equal(token, value);
        Assert.True(status.HasTelegramToken);
        Assert.Equal("••••WXYZ", status.TelegramTokenMask);
        Assert.False(status.HasGeminiKey);
    }

    [Fact]
    public async Task SaveAndGetGeminiKey_RoundTrips()
    {
        var store = new DpapiAssistantSecretStore(_directory);
        const string key = "AIzaSyA1234567890";

        var saved = await store.SaveGeminiKeyAsync(key);
        var value = await store.GetGeminiKeyAsync();

        Assert.True(saved.IsSuccess);
        Assert.Equal(key, value);
    }

    [Fact]
    public async Task SavedFile_DoesNotContainPlainText()
    {
        var store = new DpapiAssistantSecretStore(_directory);
        const string token = "123456789:ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        await store.SaveTelegramTokenAsync(token);
        var bytes = await File.ReadAllBytesAsync(store.TelegramPath);
        var text = Encoding.UTF8.GetString(bytes);

        Assert.True(File.Exists(store.TelegramPath));
        Assert.DoesNotContain(token, text);
        Assert.EndsWith(
            DpapiAssistantSecretStore.telegram_file_name,
            store.TelegramPath,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_RemovesSecretAndStatus()
    {
        var store = new DpapiAssistantSecretStore(_directory);
        await store.SaveTelegramTokenAsync("123456789:ABCDEFGHIJKLMNOPQRSTUVWXYZ");

        var deleted = await store.DeleteTelegramTokenAsync();
        var status = await store.GetStatusAsync();

        Assert.True(deleted.IsSuccess);
        Assert.False(File.Exists(store.TelegramPath));
        Assert.False(status.HasTelegramToken);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sin-formato")]
    [InlineData("123456789:corto")]
    public async Task SaveTelegramToken_Invalid_ReturnsErrorAndDoesNotWrite(string token)
    {
        var store = new DpapiAssistantSecretStore(_directory);

        var result = await store.SaveTelegramTokenAsync(token);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.InvalidTelegramToken", result.Error!.Code);
        Assert.False(File.Exists(store.TelegramPath));
    }

    [Fact]
    public async Task CorruptFile_IsTreatedAsMissing()
    {
        var store = new DpapiAssistantSecretStore(_directory);
        Directory.CreateDirectory(_directory);
        await File.WriteAllBytesAsync(store.GeminiPath, [1, 2, 3, 4]);

        var value = await store.GetGeminiKeyAsync();
        var status = await store.GetStatusAsync();

        Assert.Null(value);
        Assert.False(status.HasGeminiKey);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
