using HomeInventory.Application.Assistant;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantConversationStoreTests
{
    [Fact]
    public void GetOrCreate_SameChat_ReturnsSameConversation()
    {
        var store = new AssistantConversationStore();

        var first = store.GetOrCreate(1001);
        var second = store.GetOrCreate(1001);

        Assert.Same(first, second);
        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void GetOrCreate_DifferentChats_ReturnsDifferentConversations()
    {
        var store = new AssistantConversationStore();

        var first = store.GetOrCreate(1001);
        var second = store.GetOrCreate(2002);

        Assert.NotSame(first, second);
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void TryGet_ExistingChat_ReturnsConversation()
    {
        var store = new AssistantConversationStore();
        var conversation = store.GetOrCreate(1001);

        var found = store.TryGet(1001, out var result);

        Assert.True(found);
        Assert.Same(conversation, result);
    }

    [Fact]
    public void TryGet_MissingChat_ReturnsFalse()
    {
        var store = new AssistantConversationStore();

        var found = store.TryGet(1001, out _);

        Assert.False(found);
    }

    [Fact]
    public void Remove_ExistingChat_DiscardsConversation()
    {
        var store = new AssistantConversationStore();
        store.GetOrCreate(1001);

        var removed = store.Remove(1001);

        Assert.True(removed);
        Assert.False(store.TryGet(1001, out _));
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void Remove_MissingChat_ReturnsFalse()
    {
        var store = new AssistantConversationStore();

        var removed = store.Remove(1001);

        Assert.False(removed);
    }
}
