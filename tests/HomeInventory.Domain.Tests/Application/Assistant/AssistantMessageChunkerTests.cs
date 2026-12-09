using HomeInventory.Application.Assistant;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantMessageChunkerTests
{
    [Fact]
    public void Split_ShortReply_ReturnsSingleReplyWithButtons()
    {
        var buttons = new[] { new AssistantButton("Guardar", "ok:1") };
        var reply = new AssistantReply("Mensaje corto") { Buttons = buttons };

        var result = AssistantMessageChunker.Split(reply, 100);

        Assert.Single(result);
        Assert.Equal("Mensaje corto", result[0].Text);
        Assert.Equal(buttons, result[0].Buttons);
    }

    [Fact]
    public void Split_LongReply_SplitsOnLinesAndPutsButtonsOnLastChunk()
    {
        var lines = Enumerable.Range(1, 8).Select(index => $"Línea número {index}");
        var buttons = new[]
        {
            new AssistantButton("Guardar", "ok:1"),
            new AssistantButton("Cancelar", "no:1")
        };
        var reply = new AssistantReply(string.Join('\n', lines)) { Buttons = buttons };

        var result = AssistantMessageChunker.Split(reply, 35);

        Assert.True(result.Count > 1);
        Assert.All(result, chunk => Assert.True(chunk.Text.Length <= 35));
        for (var index = 0; index < result.Count - 1; index++)
        {
            Assert.Empty(result[index].Buttons);
        }

        Assert.Equal(buttons, result[^1].Buttons);
        Assert.Equal(string.Join('\n', lines), string.Join('\n', result.Select(chunk => chunk.Text)));
    }

    [Fact]
    public void Split_SingleVeryLongLine_HardSplitsWithoutLosingContent()
    {
        var text = new string('a', 120);
        var reply = new AssistantReply(text);

        var result = AssistantMessageChunker.Split(reply, 50);

        Assert.Equal(3, result.Count);
        Assert.Equal(50, result[0].Text.Length);
        Assert.Equal(50, result[1].Text.Length);
        Assert.Equal(20, result[2].Text.Length);
        Assert.Equal(text, string.Concat(result.Select(chunk => chunk.Text)));
    }
}
