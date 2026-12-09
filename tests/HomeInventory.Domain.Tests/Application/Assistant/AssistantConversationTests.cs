using HomeInventory.Application.Assistant;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantConversationTests
{
    private static readonly DateTimeOffset test_now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private static AssistantConversation CreateConversation() => new(1001);

    private static AssistantDraftItem CreateDraft(string name = "Leche") =>
        new(name, "Lácteos", 2m, UnitOfMeasure.Liter);

    private static AssistantDestination CreateDestination() =>
        new(Guid.NewGuid(), "Heladera", "Casa › Cocina › Heladera");

    [Fact]
    public void BeginLoad_NewOperation_CreatesPendingUntilDestination()
    {
        var conversation = CreateConversation();

        var result = conversation.BeginLoad([CreateDraft()], test_now);

        Assert.True(result.IsSuccess);
        var pending = result.Value!;
        Assert.Equal(AssistantConversationState.AwaitingDestination, conversation.State);
        Assert.Equal(AssistantPendingStep.ChooseDestination, pending.Step);
        Assert.Equal(test_now, pending.CreatedAt);
        Assert.Equal(test_now.Add(AssistantConversation.default_pending_lifetime), pending.ExpiresAt);
        Assert.False(string.IsNullOrWhiteSpace(pending.Token));
        Assert.Null(pending.Destination);
        Assert.Single(pending.Items);
    }

    [Fact]
    public void BeginLoad_WithoutItems_ReturnsValidationError()
    {
        var conversation = CreateConversation();

        var result = conversation.BeginLoad([], test_now);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.NoItems", result.Error!.Code);
        Assert.Equal(AssistantConversationState.Idle, conversation.State);
    }

    [Fact]
    public void BeginLoad_WithTooManyItems_ReturnsValidationError()
    {
        var conversation = CreateConversation();
        var items = Enumerable.Range(1, AssistantConversation.maximum_items + 1)
            .Select(index => CreateDraft($"Artículo {index}"))
            .ToArray();

        var result = conversation.BeginLoad(items, test_now);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.TooManyItems", result.Error!.Code);
        Assert.Null(conversation.Pending);
    }

    [Fact]
    public void BeginLoad_WithPendingOperation_ReturnsConflict()
    {
        var conversation = CreateConversation();
        conversation.BeginLoad([CreateDraft()], test_now);

        var result = conversation.BeginLoad([CreateDraft("Pan")], test_now.AddMinutes(1));

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.OperationInProgress", result.Error!.Code);
    }

    [Fact]
    public void BeginLoad_WithInvalidLifetime_ReturnsValidationError()
    {
        var conversation = CreateConversation();

        var result = conversation.BeginLoad([CreateDraft()], test_now, TimeSpan.Zero);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.InvalidLifetime", result.Error!.Code);
        Assert.Null(conversation.Pending);
    }

    [Fact]
    public void BeginLoad_AfterExpiration_ReplacesExpiredOperation()
    {
        var conversation = CreateConversation();
        var first = conversation.BeginLoad([CreateDraft()], test_now).Value!;

        var result = conversation.BeginLoad(
            [CreateDraft("Pan")],
            test_now.Add(AssistantConversation.default_pending_lifetime).AddMinutes(1));

        Assert.True(result.IsSuccess);
        Assert.NotEqual(first.Token, result.Value!.Token);
        Assert.Single(result.Value.Items);
    }

    [Fact]
    public void ChooseDestination_ValidToken_MovesToConfirmation()
    {
        var conversation = CreateConversation();
        var pending = conversation.BeginLoad([CreateDraft()], test_now).Value!;
        var destination = CreateDestination();

        var result = conversation.ChooseDestination(
            pending.Token,
            destination,
            test_now.AddMinutes(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(AssistantConversationState.AwaitingConfirmation, conversation.State);
        Assert.Equal(AssistantPendingStep.ConfirmLoad, result.Value!.Step);
        Assert.Equal(destination, result.Value.Destination);
    }

    [Fact]
    public void ChooseDestination_WithoutPending_ReturnsNotFound()
    {
        var conversation = CreateConversation();

        var result = conversation.ChooseDestination("token", CreateDestination(), test_now);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.NothingPending", result.Error!.Code);
    }

    [Fact]
    public void ChooseDestination_WithWrongToken_ReturnsInvalidTokenAndKeepsPending()
    {
        var conversation = CreateConversation();
        conversation.BeginLoad([CreateDraft()], test_now);

        var result = conversation.ChooseDestination("otro-token", CreateDestination(), test_now);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.InvalidToken", result.Error!.Code);
        Assert.NotNull(conversation.Pending);
        Assert.Equal(AssistantConversationState.AwaitingDestination, conversation.State);
    }

    [Fact]
    public void ChooseDestination_WithEmptySpace_ReturnsDestinationRequired()
    {
        var conversation = CreateConversation();
        var pending = conversation.BeginLoad([CreateDraft()], test_now).Value!;
        var destination = new AssistantDestination(Guid.Empty, "Heladera", "Casa › Cocina › Heladera");

        var result = conversation.ChooseDestination(pending.Token, destination, test_now);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.DestinationRequired", result.Error!.Code);
    }

    [Fact]
    public void ChooseDestination_Expired_ReturnsExpiredAndClears()
    {
        var conversation = CreateConversation();
        var pending = conversation.BeginLoad([CreateDraft()], test_now).Value!;

        var result = conversation.ChooseDestination(
            pending.Token,
            CreateDestination(),
            test_now.Add(AssistantConversation.default_pending_lifetime));

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.PendingExpired", result.Error!.Code);
        Assert.Null(conversation.Pending);
        Assert.Equal(AssistantConversationState.Idle, conversation.State);
    }

    [Fact]
    public void Confirm_BeforeChoosingDestination_ReturnsDestinationRequired()
    {
        var conversation = CreateConversation();
        var pending = conversation.BeginLoad([CreateDraft()], test_now).Value!;

        var result = conversation.Confirm(pending.Token, test_now.AddMinutes(1));

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.DestinationRequired", result.Error!.Code);
        Assert.NotNull(conversation.Pending);
    }

    [Fact]
    public void Confirm_Valid_ReturnsLoadAndConsumesPending()
    {
        var conversation = CreateConversation();
        var pending = conversation.BeginLoad([CreateDraft()], test_now).Value!;
        var destination = CreateDestination();
        conversation.ChooseDestination(pending.Token, destination, test_now.AddMinutes(1));

        var result = conversation.Confirm(pending.Token, test_now.AddMinutes(2));

        Assert.True(result.IsSuccess);
        var confirmed = result.Value!;
        Assert.Equal(pending.Token, confirmed.Token);
        Assert.Equal(destination, confirmed.Destination);
        Assert.Single(confirmed.Items);
        Assert.Equal(destination.SpaceId, conversation.LastDestinationId);
        Assert.Null(conversation.Pending);
        Assert.Equal(AssistantConversationState.Idle, conversation.State);
    }

    [Fact]
    public void Confirm_Repeated_DoesNotDuplicateOperation()
    {
        var conversation = CreateConversation();
        var pending = conversation.BeginLoad([CreateDraft()], test_now).Value!;
        conversation.ChooseDestination(pending.Token, CreateDestination(), test_now);
        conversation.Confirm(pending.Token, test_now);

        var result = conversation.Confirm(pending.Token, test_now);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.NothingPending", result.Error!.Code);
        Assert.Null(conversation.Pending);
    }

    [Fact]
    public void Confirm_WithWrongToken_ReturnsInvalidTokenAndKeepsPending()
    {
        var conversation = CreateConversation();
        var pending = conversation.BeginLoad([CreateDraft()], test_now).Value!;
        conversation.ChooseDestination(pending.Token, CreateDestination(), test_now);

        var result = conversation.Confirm("otro-token", test_now);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.InvalidToken", result.Error!.Code);
        Assert.NotNull(conversation.Pending);
        Assert.Equal(AssistantConversationState.AwaitingConfirmation, conversation.State);
    }

    [Fact]
    public void Confirm_Expired_ReturnsExpiredAndClears()
    {
        var conversation = CreateConversation();
        var pending = conversation.BeginLoad([CreateDraft()], test_now).Value!;
        conversation.ChooseDestination(pending.Token, CreateDestination(), test_now);

        var result = conversation.Confirm(
            pending.Token,
            test_now.Add(AssistantConversation.default_pending_lifetime));

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.PendingExpired", result.Error!.Code);
        Assert.Null(conversation.Pending);
    }

    [Fact]
    public void Cancel_WithPending_ReturnsCancelledAndClears()
    {
        var conversation = CreateConversation();
        var pending = conversation.BeginLoad([CreateDraft()], test_now).Value!;

        var result = conversation.Cancel(pending.Token, test_now.AddMinutes(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(AssistantCancelOutcome.Cancelled, result.Value);
        Assert.Null(conversation.Pending);
        Assert.Equal(AssistantConversationState.Idle, conversation.State);
    }

    [Fact]
    public void Cancel_WithoutPending_ReturnsNothingToCancel()
    {
        var conversation = CreateConversation();

        var result = conversation.Cancel(null, test_now);

        Assert.True(result.IsSuccess);
        Assert.Equal(AssistantCancelOutcome.NothingToCancel, result.Value);
    }

    [Fact]
    public void Cancel_WithWrongToken_ReturnsInvalidTokenAndKeepsPending()
    {
        var conversation = CreateConversation();
        conversation.BeginLoad([CreateDraft()], test_now);

        var result = conversation.Cancel("otro-token", test_now);

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.InvalidToken", result.Error!.Code);
        Assert.NotNull(conversation.Pending);
    }

    [Fact]
    public void Cancel_Expired_ReturnsExpiredAndClears()
    {
        var conversation = CreateConversation();
        conversation.BeginLoad([CreateDraft()], test_now);

        var result = conversation.Cancel(
            null,
            test_now.Add(AssistantConversation.default_pending_lifetime));

        Assert.True(result.IsSuccess);
        Assert.Equal(AssistantCancelOutcome.Expired, result.Value);
        Assert.Null(conversation.Pending);
    }

    [Fact]
    public void PruneExpired_ExpiredOperation_ReturnsToIdle()
    {
        var conversation = CreateConversation();
        conversation.BeginLoad([CreateDraft()], test_now);

        conversation.PruneExpired(
            test_now.Add(AssistantConversation.default_pending_lifetime).AddSeconds(1));

        Assert.Null(conversation.Pending);
        Assert.Equal(AssistantConversationState.Idle, conversation.State);
    }
}
