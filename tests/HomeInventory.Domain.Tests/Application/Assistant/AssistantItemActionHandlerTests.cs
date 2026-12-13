using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantItemActionHandlerTests
{
    private static readonly DateTimeOffset test_now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task StartDeleteAsync_WithSingleMatch_ShowsConfirmationWithoutDeleting()
    {
        var inventory = new StubInventory
        {
            Matches =
            [
                CreateMatch("Mueble Marrón", "Living", 1m)
            ]
        };
        var (handler, _) = CreateHandler(inventory);

        var result = await handler.StartDeleteAsync(100, "Eliminá el mueble marrón");

        Assert.True(result.IsSuccess);
        var reply = Assert.Single(result.Value!);
        Assert.Contains("¿Eliminar «Mueble Marrón»?", reply.Text);
        Assert.Contains("no se borra definitivamente", reply.Text);
        Assert.Contains(AssistantText.confirm_delete_label, reply.Buttons.Select(button => button.Label));
        Assert.Contains(AssistantText.cancel_label, reply.Buttons.Select(button => button.Label));
        Assert.Empty(inventory.DeletedItemIds);
    }

    [Fact]
    public async Task HandleCallbackAsync_ConfirmDelete_DeletesOnceAndConsumesToken()
    {
        var inventory = new StubInventory
        {
            Matches =
            [
                CreateMatch("Mueble Marrón", "Living", 1m)
            ]
        };
        var (handler, _) = CreateHandler(inventory);
        var started = await handler.StartDeleteAsync(100, "Eliminá el mueble marrón");
        var token = ButtonToken(started.Value![0], AssistantText.confirm_delete_label);

        var confirmed = await handler.HandleCallbackAsync(100, token);
        var repeated = await handler.HandleCallbackAsync(100, token);

        Assert.True(confirmed.IsSuccess);
        Assert.Contains("Eliminé «Mueble Marrón»", confirmed.Value![0].Text);
        Assert.Single(inventory.DeletedItemIds);
        Assert.True(repeated.IsFailure);
        Assert.Equal(AssistantErrors.InvalidToken.Code, repeated.Error!.Code);
    }

    [Fact]
    public async Task StartDeleteAsync_WithSeveralMatches_AsksToPickOne()
    {
        var inventory = new StubInventory
        {
            Matches =
            [
                CreateMatch("Mueble Marrón", "Living", 1m),
                CreateMatch("Mueble Marrón chico", "Dormitorio", 2m)
            ]
        };
        var (handler, _) = CreateHandler(inventory);

        var started = await handler.StartDeleteAsync(100, "Eliminá el mueble marrón");
        var reply = Assert.Single(started.Value!);
        Assert.Contains("Encontré 2 artículos", reply.Text);
        var pick = ButtonToken(reply, reply.Buttons[1].Label);

        var picked = await handler.HandleCallbackAsync(100, pick);
        Assert.True(picked.IsSuccess);
        Assert.Contains("¿Eliminar «Mueble Marrón chico»?", picked.Value![0].Text);
        Assert.Empty(inventory.DeletedItemIds);

        var confirm = ButtonToken(picked.Value![0], AssistantText.confirm_delete_label);
        await handler.HandleCallbackAsync(100, confirm);
        Assert.Equal(
            [inventory.Matches[1].ItemId],
            inventory.DeletedItemIds);
    }

    [Fact]
    public async Task StartMoveAsync_WithDestination_ConfirmsAndMoves()
    {
        var item = CreateMatch("Taladro", "Garage", 1m);
        var inventory = new StubInventory
        {
            Matches = [item],
            Destinations = [CreateDestination("Caja 2", "Casa › Garage › Caja 2")]
        };
        var (handler, _) = CreateHandler(inventory);

        var started = await handler.StartMoveAsync(
            100,
            "Mové el taladro a la caja 2");
        Assert.True(started.IsSuccess);
        var reply = Assert.Single(started.Value!);
        Assert.Contains("¿Mover «Taladro»?", reply.Text);
        Assert.Contains("Hacia: <b>Casa › Garage › Caja 2</b>", reply.Text);
        Assert.Contains(AssistantText.confirm_move_label, reply.Buttons.Select(button => button.Label));

        var confirmed = await handler.HandleCallbackAsync(
            100,
            ButtonToken(reply, AssistantText.confirm_move_label));

        Assert.True(confirmed.IsSuccess);
        var moved = Assert.Single(inventory.MovedItems);
        Assert.Equal(item.ItemId, moved.ItemId);
        Assert.Equal(inventory.Destinations[0].SpaceId, moved.SpaceId);
    }

    [Fact]
    public async Task StartMoveAsync_WithoutDestination_OffersRecentSpacesAndAcceptsTypedName()
    {
        var inventory = new StubInventory
        {
            Matches = [CreateMatch("Leche", "Cocina", 2m)],
            Destinations = [CreateDestination("Alacena", "Casa › Cocina › Alacena")],
            RecentDestinations =
            [
                CreateDestination("Heladera", "Casa › Cocina › Heladera"),
                CreateDestination("Alacena", "Casa › Cocina › Alacena")
            ]
        };
        var (handler, _) = CreateHandler(inventory);

        var started = await handler.StartMoveAsync(100, "Mové la leche");
        var reply = Assert.Single(started.Value!);
        Assert.Contains("¿A qué espacio lo muevo?", reply.Text);
        Assert.Contains("📍 Heladera", reply.Buttons.Select(button => button.Label));
        Assert.Contains(AssistantText.search_destination_label, reply.Buttons.Select(button => button.Label));

        var typed = await handler.HandlePendingTextAsync(100, "alacena");

        Assert.True(typed.IsSuccess);
        Assert.Contains("¿Mover «Leche»?", typed.Value![0].Text);
        Assert.Contains("Hacia: <b>Casa › Cocina › Alacena</b>", typed.Value![0].Text);
    }

    [Fact]
    public async Task HandleCallbackAsync_Cancel_RemovesPendingOperation()
    {
        var inventory = new StubInventory
        {
            Matches = [CreateMatch("Leche", "Cocina", 2m)]
        };
        var (handler, _) = CreateHandler(inventory);
        var started = await handler.StartDeleteAsync(100, "Eliminá la leche");

        var cancelled = await handler.HandleCallbackAsync(
            100,
            ButtonToken(started.Value![0], AssistantText.cancel_label));

        Assert.True(cancelled.IsSuccess);
        Assert.Contains("Operación cancelada", cancelled.Value![0].Text);
        Assert.False(handler.HasPendingOperation(100));
        Assert.Empty(inventory.DeletedItemIds);
    }

    [Fact]
    public async Task HandleCallbackAsync_ExpiredToken_FailsAndDropsPending()
    {
        var inventory = new StubInventory
        {
            Matches = [CreateMatch("Leche", "Cocina", 2m)]
        };
        var clock = new MutableClock(test_now);
        var handler = new AssistantItemActionHandler(inventory, clock);
        var started = await handler.StartDeleteAsync(100, "Eliminá la leche");
        var token = ButtonToken(started.Value![0], AssistantText.confirm_delete_label);

        clock.UtcNow = test_now.Add(AssistantItemActionHandler.pending_lifetime);
        var result = await handler.HandleCallbackAsync(100, token);

        Assert.True(result.IsFailure);
        Assert.False(handler.HasPendingOperation(100));
    }

    [Fact]
    public async Task StartDeleteAsync_WithoutMatches_ExplainsWithoutPending()
    {
        var inventory = new StubInventory();
        var (handler, _) = CreateHandler(inventory);

        var result = await handler.StartDeleteAsync(100, "Eliminá el unicornio");

        Assert.True(result.IsSuccess);
        Assert.Contains("No encontré «unicornio»", result.Value![0].Text);
        Assert.False(handler.HasPendingOperation(100));
    }

    private static (AssistantItemActionHandler Handler, AssistantItemActionStore Store)
        CreateHandler(StubInventory inventory)
    {
        var store = new AssistantItemActionStore();
        return (
            new AssistantItemActionHandler(inventory, new FixedClock(), store),
            store);
    }

    private static AssistantItemMatch CreateMatch(
        string name,
        string location,
        decimal quantity) =>
        new(
            Guid.NewGuid(),
            name,
            "Herramientas",
            location,
            quantity,
            UnitOfMeasure.Unit,
            0m,
            []);

    private static AssistantDestination CreateDestination(
        string name,
        string path) =>
        new(Guid.NewGuid(), name, path);

    private static string ButtonToken(AssistantReply reply, string label) =>
        reply.Buttons.Single(button => button.Label == label).CallbackData;

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => test_now;
    }

    private sealed class MutableClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private sealed class StubInventory : IAssistantInventory
    {
        public IReadOnlyList<AssistantItemMatch> Matches { get; set; } = [];

        public IReadOnlyList<AssistantDestination> Destinations { get; set; } = [];

        public IReadOnlyList<AssistantDestination> RecentDestinations { get; set; } = [];

        public List<Guid> DeletedItemIds { get; } = [];

        public List<(Guid ItemId, Guid SpaceId)> MovedItems { get; } = [];

        public Task<Result<IReadOnlyList<AssistantItemMatch>>> SearchAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantItemMatch>>.Success(Matches));

        public Task<Result<IReadOnlyList<AssistantDestination>>> ListRecentDestinationsAsync(
            int limit,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success(
                RecentDestinations.Take(limit).ToArray()));

        public Task<Result<IReadOnlyList<AssistantDestination>>> FindDestinationsAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success(
                Destinations
                    .Where(destination => destination.Name.Contains(
                        query,
                        StringComparison.OrdinalIgnoreCase))
                    .ToArray()));

        public Task<Result<IReadOnlyList<AssistantCategoryOption>>> ListCategoriesAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantCategoryOption>>.Success([]));

        public Task<Result<Guid>> CreateItemAsync(
            AssistantNewItem item,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result> AddStockAsync(
            AssistantStockAddition addition,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public List<AssistantExpiringLot> ExpiringLots { get; } = [];

        public int? RequestedExpiryDays { get; private set; }

        public List<(Guid ItemId, byte[] Bytes)> AttachedPhotos { get; } = [];

        public Task<Result> AttachItemPhotoAsync(
            Guid item_id,
            AssistantPhotoContent photo,
            CancellationToken cancellation_token = default)
        {
            AttachedPhotos.Add((item_id, photo.JpegBytes.ToArray()));
            return Task.FromResult(Result.Success());
        }

        public Task<Result<AssistantExpiryReport>> ListExpiringAsync(
            int? days,
            CancellationToken cancellation_token = default)
        {
            RequestedExpiryDays = days;
            return Task.FromResult(Result<AssistantExpiryReport>.Success(
                new AssistantExpiryReport(new DateOnly(2026, 12, 9), days ?? 14, ExpiringLots)));
        }

        public Task<Result<IReadOnlyList<AssistantFoodItem>>> ListFoodItemsAsync(
            int limit,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result> UpdateItemAsync(
            AssistantItemUpdate update,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result> SetItemQuantityAsync(
            Guid item_id,
            decimal quantity,
            UnitOfMeasure unit,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result> SetItemExpiryAsync(
            Guid item_id,
            DateOnly expiry_date,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result> ChangeItemCategoryAsync(
            Guid item_id,
            Guid category_id,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result> DeleteItemAsync(
            Guid item_id,
            CancellationToken cancellation_token = default)
        {
            DeletedItemIds.Add(item_id);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<IReadOnlyList<AssistantContact>>> ListContactsAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantContact>>.Success([]));

        public Task<Result<AssistantContact>> CreateContactAsync(
            string name,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantContact>.Success(new AssistantContact(Guid.NewGuid(), name)));

        public Task<Result<Guid>> LendAsync(
            AssistantNewLoan loan,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<Guid>.Success(Guid.NewGuid()));

        public Task<Result<IReadOnlyList<AssistantLoanInfo>>> ListOpenLoansAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantLoanInfo>>.Success([]));

        public List<HomeInventory.Application.Notifications.NotificationDto> PendingNotifications { get; } = [];

        public Result? NotificationsFailure { get; set; }

        public Task<Result<IReadOnlyList<HomeInventory.Application.Notifications.NotificationDto>>> ListNotificationsAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(NotificationsFailure is { } failure
                ? Result<IReadOnlyList<HomeInventory.Application.Notifications.NotificationDto>>.Failure(failure.Error!)
                : Result<IReadOnlyList<HomeInventory.Application.Notifications.NotificationDto>>.Success(PendingNotifications));

        public Task<Result> ReturnLoanAsync(
            Guid loan_id,
            Guid destination_space_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> MoveItemAsync(
            Guid item_id,
            Guid destination_space_id,
            CancellationToken cancellation_token = default)
        {
            MovedItems.Add((item_id, destination_space_id));
            return Task.FromResult(Result.Success());
        }
    }
}
