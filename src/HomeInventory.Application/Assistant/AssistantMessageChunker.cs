using System.Text;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Divide una respuesta larga en varios mensajes respetando el límite de
/// caracteres de Telegram. Los botones se adjuntan únicamente al último tramo.
/// </summary>
public static class AssistantMessageChunker
{
    public const int default_maximum_length = 4096;

    public static IReadOnlyList<AssistantReply> Split(
        AssistantReply reply,
        int maximum_length = default_maximum_length)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (maximum_length <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximum_length),
                "La longitud máxima debe ser positiva.");
        }

        var text = reply.Text ?? string.Empty;
        if (text.Length <= maximum_length)
        {
            return [reply];
        }

        var chunks = SplitText(text, maximum_length);
        var replies = new List<AssistantReply>(chunks.Count);
        for (var index = 0; index < chunks.Count; index++)
        {
            var is_last = index == chunks.Count - 1;
            replies.Add(is_last
                ? new AssistantReply(chunks[index]) { Buttons = reply.Buttons }
                : new AssistantReply(chunks[index]));
        }

        return replies;
    }

    private static List<string> SplitText(string text, int maximum_length)
    {
        var chunks = new List<string>();
        var current = new StringBuilder();
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        foreach (var line in lines)
        {
            if (line.Length > maximum_length)
            {
                FlushIfNotEmpty(chunks, current);
                AppendLongLine(chunks, line, maximum_length);
                continue;
            }

            var extra = current.Length == 0 ? line.Length : line.Length + 1;
            if (current.Length + extra > maximum_length)
            {
                FlushIfNotEmpty(chunks, current);
            }

            if (current.Length > 0)
            {
                current.Append('\n');
            }

            current.Append(line);
        }

        FlushIfNotEmpty(chunks, current);
        if (chunks.Count == 0)
        {
            chunks.Add(string.Empty);
        }

        return chunks;
    }

    private static void AppendLongLine(List<string> chunks, string line, int maximum_length)
    {
        var offset = 0;
        while (offset < line.Length)
        {
            var length = Math.Min(maximum_length, line.Length - offset);
            chunks.Add(line.Substring(offset, length));
            offset += length;
        }
    }

    private static void FlushIfNotEmpty(List<string> chunks, StringBuilder current)
    {
        if (current.Length == 0)
        {
            return;
        }

        chunks.Add(current.ToString());
        current.Clear();
    }
}
