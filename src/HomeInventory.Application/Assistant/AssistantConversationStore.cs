using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Estados pendientes en memoria, uno por chat. No se guardan en la base: si la
/// app se cierra, las operaciones a medio confirmar se descartan.
/// </summary>
public sealed class AssistantConversationStore
{
    private readonly ConcurrentDictionary<long, AssistantConversation> _conversations = new();

    public int Count => _conversations.Count;

    public AssistantConversation GetOrCreate(long chat_id) =>
        _conversations.GetOrAdd(chat_id, static id => new AssistantConversation(id));

    public bool TryGet(
        long chat_id,
        [NotNullWhen(true)] out AssistantConversation? conversation) =>
        _conversations.TryGetValue(chat_id, out conversation);

    public bool Remove(long chat_id) => _conversations.TryRemove(chat_id, out _);
}
