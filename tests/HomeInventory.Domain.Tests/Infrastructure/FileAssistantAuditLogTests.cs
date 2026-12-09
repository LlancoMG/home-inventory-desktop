using System.Text.Json;
using HomeInventory.Application.Assistant;
using HomeInventory.Infrastructure.Assistant;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class FileAssistantAuditLogTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "home-inventory-assistant-audit",
        Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(
        _directory,
        FileAssistantAuditLog.file_name);

    [Fact]
    public async Task Write_AppendsOneJsonLineWithoutFreeTextOrSecrets()
    {
        var log = new FileAssistantAuditLog(_directory);
        var entry = new AssistantAuditEntry(
            new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero),
            100,
            200,
            Guid.NewGuid(),
            "message",
            "ok",
            42);

        await log.WriteAsync(entry);

        var lines = await File.ReadAllLinesAsync(FilePath);
        var line = Assert.Single(lines);
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        Assert.Equal(100, root.GetProperty("chatId").GetInt64());
        Assert.Equal(200, root.GetProperty("userId").GetInt64());
        Assert.Equal("message", root.GetProperty("action").GetString());
        Assert.Equal("ok", root.GetProperty("result").GetString());
        Assert.Equal(42, root.GetProperty("durationMilliseconds").GetInt64());
        Assert.False(root.TryGetProperty("text", out _));
        Assert.False(root.TryGetProperty("message", out _));
        Assert.False(root.TryGetProperty("photo", out _));
        Assert.False(root.TryGetProperty("token", out _));
    }

    [Fact]
    public async Task Write_MultipleEntries_KeepsOrder()
    {
        var log = new FileAssistantAuditLog(_directory);
        for (var index = 0; index < 3; index++)
        {
            await log.WriteAsync(new AssistantAuditEntry(
                new DateTimeOffset(2026, 12, 6, 15, index, 0, TimeSpan.Zero),
                index + 1,
                200,
                null,
                "query",
                "ok",
                index));
        }

        var lines = await File.ReadAllLinesAsync(FilePath);

        Assert.Equal(3, lines.Length);
        Assert.All(lines, line =>
        {
            using var document = JsonDocument.Parse(line);
            Assert.Equal("query", document.RootElement.GetProperty("action").GetString());
        });
    }

    [Fact]
    public async Task Write_WhenFileReachesLimit_RotatesToBackup()
    {
        Directory.CreateDirectory(_directory);
        await using (var stream = File.Create(FilePath))
        {
            stream.SetLength(FileAssistantAuditLog.maximum_file_bytes);
        }

        var log = new FileAssistantAuditLog(_directory);
        await log.WriteAsync(new AssistantAuditEntry(
            new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero),
            1,
            2,
            null,
            "callback",
            "ok",
            1));

        Assert.True(File.Exists(FilePath + ".1"));
        var info = new FileInfo(FilePath);
        Assert.True(info.Length < FileAssistantAuditLog.maximum_file_bytes);
    }

    [Fact]
    public async Task Write_WithEmptyEntry_StillWritesValidJson()
    {
        var log = new FileAssistantAuditLog(_directory);

        await log.WriteAsync(new AssistantAuditEntry(
            DateTimeOffset.UtcNow,
            1,
            1,
            null,
            "photo",
            "error",
            0));

        var line = Assert.Single(await File.ReadAllLinesAsync(FilePath));
        using var document = JsonDocument.Parse(line);
        Assert.Equal("photo", document.RootElement.GetProperty("action").GetString());
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
