using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace HomeInventory.Application.Assistant;

public sealed record AssistantQueryMatch(string Token, AssistantItemMatch Item);

/// <summary>
/// Resultados recientes de una consulta en un chat. Los botones usan un token
/// opaco; el identificador interno del artículo no sale de la aplicación.
/// </summary>
public sealed record AssistantQuerySession(
    AssistantIntent Intent,
    IReadOnlyList<AssistantQueryMatch> Matches,
    DateTimeOffset ExpiresAt)
{
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;
}

public sealed class AssistantQueryStore
{
    private readonly ConcurrentDictionary<long, AssistantQuerySession> _sessions = new();

    public int Count => _sessions.Count;

    public AssistantQuerySession Remember(
        long chat_id,
        AssistantIntent intent,
        IReadOnlyList<AssistantItemMatch> matches,
        DateTimeOffset now,
        TimeSpan lifetime)
    {
        if (lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lifetime),
                "El tiempo de vida debe ser positivo.");
        }

        var entries = matches
            .Select(match => new AssistantQueryMatch(
                Guid.NewGuid().ToString("N"),
                match))
            .ToArray();
        var session = new AssistantQuerySession(
            intent,
            entries,
            now.Add(lifetime));
        _sessions[chat_id] = session;
        return session;
    }

    public bool TryResolve(
        long chat_id,
        string token,
        DateTimeOffset now,
        [NotNullWhen(true)] out AssistantItemMatch? match,
        out AssistantIntent intent)
    {
        match = null;
        intent = AssistantIntent.Unknown;
        if (!_sessions.TryGetValue(chat_id, out var session))
        {
            return false;
        }

        if (session.IsExpired(now))
        {
            _sessions.TryRemove(chat_id, out _);
            return false;
        }

        intent = session.Intent;
        var entry = session.Matches.FirstOrDefault(item => item.Token == token);
        if (entry is null)
        {
            return false;
        }

        match = entry.Item;
        return true;
    }

    public bool Remove(long chat_id) => _sessions.TryRemove(chat_id, out _);
}
