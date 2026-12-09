using HomeInventory.Infrastructure.Telegram;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class JsonTelegramUpdateStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "home-inventory-telegram-tests",
        Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(
        _directory,
        JsonTelegramUpdateStore.file_name);

    [Fact]
    public async Task GetLastUpdateIdAsync_MissingFile_ReturnsNull()
    {
        var store = new JsonTelegramUpdateStore(FilePath);

        var result = await store.GetLastUpdateIdAsync();

        Assert.Null(result);
    }

    [Fact]
    public async Task SaveAndGet_RoundTrips()
    {
        var store = new JsonTelegramUpdateStore(FilePath);

        await store.SaveLastUpdateIdAsync(12345);

        Assert.Equal(12345, await store.GetLastUpdateIdAsync());
        Assert.True(File.Exists(FilePath));
    }

    [Fact]
    public async Task Save_CreatesMissingDirectory()
    {
        var nested_path = Path.Combine(_directory, "nested", "telegram.lastsync.json");
        var store = new JsonTelegramUpdateStore(nested_path);

        await store.SaveLastUpdateIdAsync(7);

        Assert.True(File.Exists(nested_path));
    }

    [Fact]
    public async Task Save_OverwritesPreviousValue()
    {
        var store = new JsonTelegramUpdateStore(FilePath);
        await store.SaveLastUpdateIdAsync(10);

        await store.SaveLastUpdateIdAsync(20);

        Assert.Equal(20, await store.GetLastUpdateIdAsync());
    }

    [Fact]
    public async Task GetLastUpdateIdAsync_CorruptFile_ReturnsNull()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "no es json");
        var store = new JsonTelegramUpdateStore(FilePath);

        var result = await store.GetLastUpdateIdAsync();

        Assert.Null(result);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
