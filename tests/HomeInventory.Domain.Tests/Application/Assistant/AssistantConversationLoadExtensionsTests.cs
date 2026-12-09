using HomeInventory.Application.Assistant;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantConversationLoadExtensionsTests
{
    private static readonly DateTimeOffset test_now = new(2026, 12, 6, 18, 0, 0, TimeSpan.Zero);

    private static AssistantDestination CreateDestination() =>
        new(Guid.NewGuid(), "Alacena", "Casa › Cocina › Alacena");

    private static AssistantDraftItem CreateDuplicateDraft(string name = "Leche") =>
        new(name, "Comida", 2m, UnitOfMeasure.Liter)
        {
            CategoryId = Guid.NewGuid(),
            Duplicate = new AssistantDuplicateMatch(
                Guid.NewGuid(),
                name,
                "Comida",
                "Casa › Cocina › Heladera",
                1m,
                UnitOfMeasure.Liter,
                "nombre exacto")
        };

    [Fact]
    public void BeginLoad_WithDuplicates_StartsInResolveDuplicatesUntilResolved()
    {
        var conversation = new AssistantConversation(10);
        var begin = conversation.BeginLoad([CreateDuplicateDraft()], test_now);

        Assert.True(begin.IsSuccess);
        Assert.Equal(AssistantConversationState.AwaitingDuplicateResolution, conversation.State);
        Assert.Equal(AssistantPendingStep.ResolveDuplicates, begin.Value!.Step);

        var blocked_destination = conversation.ChooseDestination(
            begin.Value.Token,
            CreateDestination(),
            test_now.AddMinutes(1));
        Assert.True(blocked_destination.IsFailure);
        Assert.Equal("Assistant.DuplicateResolutionRequired", blocked_destination.Error!.Code);

        var resolved = conversation.ResolveDuplicate(
            begin.Value.Token,
            0,
            AssistantDuplicateAction.AddToExisting,
            test_now.AddMinutes(1));
        Assert.True(resolved.IsSuccess);
        Assert.Equal(AssistantConversationState.AwaitingDestination, conversation.State);
        Assert.Equal(AssistantPendingStep.ChooseDestination, resolved.Value!.Step);
    }

    [Fact]
    public void ResolveDuplicate_SkipAllItems_ReturnsConversationToIdle()
    {
        var conversation = new AssistantConversation(10);
        var pending = conversation.BeginLoad([CreateDuplicateDraft()], test_now).Value!;

        var resolved = conversation.ResolveDuplicate(
            pending.Token,
            0,
            AssistantDuplicateAction.Skip,
            test_now.AddMinutes(1));

        Assert.True(resolved.IsSuccess);
        Assert.Equal(AssistantConversationState.Idle, conversation.State);
        Assert.Null(conversation.Pending);
    }

    [Fact]
    public void ReopenDestinationSelection_FromConfirmation_ReturnsToAwaitingDestination()
    {
        var conversation = new AssistantConversation(10);
        var pending = conversation.BeginLoad(
            [new AssistantDraftItem("Arroz", "Comida", 1m, UnitOfMeasure.Kilogram)],
            test_now).Value!;
        conversation.ChooseDestination(pending.Token, CreateDestination(), test_now.AddMinutes(1));

        var reopened = conversation.ReopenDestinationSelection(pending.Token, test_now.AddMinutes(2));

        Assert.True(reopened.IsSuccess);
        Assert.Equal(AssistantConversationState.AwaitingDestination, conversation.State);
        Assert.Null(reopened.Value!.Destination);
    }

    [Fact]
    public void BeginRetryLoad_AfterConfirmedConsumption_CreatesNewTokenInConfirmation()
    {
        var conversation = new AssistantConversation(10);
        var draft = new AssistantDraftItem("Yerba", "Comida", 1m, UnitOfMeasure.Package);
        var destination = CreateDestination();
        var pending = conversation.BeginLoad([draft], test_now).Value!;
        conversation.ChooseDestination(pending.Token, destination, test_now.AddMinutes(1));
        var confirmed = conversation.Confirm(pending.Token, test_now.AddMinutes(2)).Value!;

        var retry = conversation.BeginRetryLoad([draft], destination, test_now.AddMinutes(3));

        Assert.True(retry.IsSuccess);
        Assert.NotEqual(confirmed.Token, retry.Value!.Token);
        Assert.Equal(AssistantConversationState.AwaitingConfirmation, conversation.State);
        Assert.Equal(destination, retry.Value.Destination);
    }
}
