using HomeInventory.Application.Assistant;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantQueryStoreTests
{
    private static readonly DateTimeOffset test_now =
        new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan lifetime = TimeSpan.FromMinutes(10);

    [Fact]
    public void Remember_CreatesOneOpaqueTokenPerMatch()
    {
        var store = new AssistantQueryStore();
        var matches = new[]
        {
            CreateMatch("Taladro"),
            CreateMatch("Martillo"),
            CreateMatch("Destornillador")
        };

        var session = store.Remember(
            100,
            AssistantIntent.FindItem,
            matches,
            test_now,
            lifetime);

        Assert.Equal(3, session.Matches.Count);
        Assert.Equal(3, session.Matches.Select(entry => entry.Token).Distinct().Count());
        Assert.All(session.Matches, entry => Assert.Equal(32, entry.Token.Length));
        Assert.Equal(test_now.Add(lifetime), session.ExpiresAt);
        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void TryResolve_ReturnsItemAndOriginalIntent()
    {
        var store = new AssistantQueryStore();
        var match = CreateMatch("Leche");
        var session = store.Remember(
            100,
            AssistantIntent.CheckStock,
            [match],
            test_now,
            lifetime);

        var resolved = store.TryResolve(
            100,
            session.Matches[0].Token,
            test_now,
            out var resolved_match,
            out var intent);

        Assert.True(resolved);
        Assert.Same(match, resolved_match);
        Assert.Equal(AssistantIntent.CheckStock, intent);
    }

    [Fact]
    public void TryResolve_ExpiredSession_ReturnsFalseAndRemovesIt()
    {
        var store = new AssistantQueryStore();
        var session = store.Remember(
            100,
            AssistantIntent.FindItem,
            [CreateMatch("Taladro")],
            test_now,
            lifetime);

        var resolved = store.TryResolve(
            100,
            session.Matches[0].Token,
            test_now.Add(lifetime),
            out _,
            out _);

        Assert.False(resolved);
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void TryResolve_UnknownChatOrToken_ReturnsFalse()
    {
        var store = new AssistantQueryStore();
        var session = store.Remember(
            100,
            AssistantIntent.FindItem,
            [CreateMatch("Taladro")],
            test_now,
            lifetime);

        Assert.False(store.TryResolve(200, session.Matches[0].Token, test_now, out _, out _));
        Assert.False(store.TryResolve(100, "no-existe", test_now, out _, out _));
    }

    [Fact]
    public void Remember_ReplacesPreviousSession()
    {
        var store = new AssistantQueryStore();
        var first = store.Remember(
            100,
            AssistantIntent.FindItem,
            [CreateMatch("Taladro")],
            test_now,
            lifetime);
        var second = store.Remember(
            100,
            AssistantIntent.FindItem,
            [CreateMatch("Martillo")],
            test_now,
            lifetime);

        Assert.False(store.TryResolve(
            100,
            first.Matches[0].Token,
            test_now,
            out _,
            out _));
        Assert.True(store.TryResolve(
            100,
            second.Matches[0].Token,
            test_now,
            out _,
            out _));
    }

    [Fact]
    public void Remove_DeletesSession()
    {
        var store = new AssistantQueryStore();
        store.Remember(
            100,
            AssistantIntent.FindItem,
            [CreateMatch("Taladro")],
            test_now,
            lifetime);

        Assert.True(store.Remove(100));
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void Remember_NonPositiveLifetime_Throws()
    {
        var store = new AssistantQueryStore();

        Assert.Throws<ArgumentOutOfRangeException>(() => store.Remember(
            100,
            AssistantIntent.FindItem,
            [CreateMatch("Taladro")],
            test_now,
            TimeSpan.Zero));
    }

    private static AssistantItemMatch CreateMatch(string name) =>
        new(
            Guid.NewGuid(),
            name,
            "Herramientas",
            "Casa > Garaje > Estante 1",
            1m,
            UnitOfMeasure.Unit,
            0m,
            []);
}
