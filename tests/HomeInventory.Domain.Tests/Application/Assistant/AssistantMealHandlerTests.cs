using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantMealHandlerTests
{
    [Fact]
    public async Task SuggestAsync_NoFoodItems_ReturnsGuidanceWithoutCallingModel()
    {
        var inventory = new StubInventory([]);
        var model = new StubModel(Result<AssistantMealSuggestions>.Success(
            new AssistantMealSuggestions([])));
        var handler = new AssistantMealHandler(inventory, model);

        var result = await handler.SuggestAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(
            AssistantMealHandler.empty_message,
            Assert.Single(result.Value!).Text);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task SuggestAsync_WithFoodItems_FormatsSuggestions()
    {
        var inventory = new StubInventory([
            new AssistantFoodItem("Arroz", 1m, UnitOfMeasure.Kilogram, new DateOnly(2026, 12, 20))
        ]);
        var model = new StubModel(Result<AssistantMealSuggestions>.Success(
            new AssistantMealSuggestions([
                new AssistantMealSuggestion(
                    "Arroz con verduras",
                    "Salteá las verduras y mezclá con el arroz.",
                    ["arroz", "verduras"],
                    ["queso"])
            ])));
        var handler = new AssistantMealHandler(inventory, model);

        var result = await handler.SuggestAsync();

        Assert.True(result.IsSuccess);
        var text = Assert.Single(result.Value!).Text;
        Assert.Contains("Arroz con verduras", text);
        Assert.Contains("Usa: arroz, verduras", text);
        Assert.Contains("Opcional: queso", text);
        Assert.Equal(1, model.Calls);
        Assert.Single(model.Received!);
    }

    [Fact]
    public async Task SuggestAsync_PrioritizingExpiring_PassesOptionsAndMarksIngredients()
    {
        var today = new DateOnly(2026, 12, 9);
        var inventory = new StubInventory([
            new AssistantFoodItem("Leche", 1m, UnitOfMeasure.Liter, today.AddDays(1)),
            new AssistantFoodItem("Arroz", 1m, UnitOfMeasure.Kilogram, today.AddDays(60))
        ]);
        var model = new StubModel(Result<AssistantMealSuggestions>.Success(
            new AssistantMealSuggestions([
                new AssistantMealSuggestion("Arroz con leche", "Cociná el arroz en la leche.", ["leche", "arroz"], [])
            ])));
        var handler = new AssistantMealHandler(
            inventory,
            model,
            new FixedClock(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero)));

        var result = await handler.SuggestAsync("recetas priorizando lo que se vence");

        Assert.True(result.IsSuccess);
        Assert.NotNull(model.ReceivedOptions);
        Assert.True(model.ReceivedOptions!.PrioritizeExpiring);
        Assert.Equal(today, model.ReceivedOptions.Today);
        var text = Assert.Single(result.Value!).Text;
        Assert.Contains("Comidas para aprovechar lo que vence", text);
        Assert.Contains("• Leche — vence mañana", text);
        Assert.DoesNotContain("• Arroz", text);
        Assert.Contains("Usa: leche ⏰, arroz", text);
    }

    [Fact]
    public async Task SuggestAsync_WithoutPriority_DoesNotListExpiringHeader()
    {
        var inventory = new StubInventory([
            new AssistantFoodItem("Arroz", 1m, UnitOfMeasure.Kilogram, null)
        ]);
        var model = new StubModel(Result<AssistantMealSuggestions>.Success(
            new AssistantMealSuggestions([
                new AssistantMealSuggestion("Arroz blanco", "Hervilo.", ["arroz"], [])
            ])));
        var handler = new AssistantMealHandler(inventory, model);

        var result = await handler.SuggestAsync("¿qué puedo cocinar?");

        Assert.False(model.ReceivedOptions!.PrioritizeExpiring);
        Assert.DoesNotContain("Por vencer", Assert.Single(result.Value!).Text);
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    [Fact]
    public async Task SuggestAsync_ModelFailure_PropagatesError()
    {
        var inventory = new StubInventory([
            new AssistantFoodItem("Arroz", 1m, UnitOfMeasure.Kilogram, null)
        ]);
        var model = new StubModel(
            Result<AssistantMealSuggestions>.Failure(AssistantModelErrors.Blocked));
        var handler = new AssistantMealHandler(inventory, model);

        var result = await handler.SuggestAsync();

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.Blocked", result.Error!.Code);
    }

    private sealed class StubInventory(IReadOnlyList<AssistantFoodItem> items) : IAssistantInventory
    {
        public Task<Result<IReadOnlyList<AssistantItemMatch>>> SearchAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<IReadOnlyList<AssistantDestination>>> ListRecentDestinationsAsync(
            int limit,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<IReadOnlyList<AssistantDestination>>> FindDestinationsAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<IReadOnlyList<AssistantCategoryOption>>> ListCategoriesAsync(
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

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
            Task.FromResult(Result<IReadOnlyList<AssistantFoodItem>>.Success(items));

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
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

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
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();
    }

    private sealed class StubModel(Result<AssistantMealSuggestions> result) : IAssistantModel
    {
        public int Calls { get; private set; }

        public IReadOnlyList<AssistantFoodItem>? Received { get; private set; }

        public AssistantMealOptions? ReceivedOptions { get; private set; }

        public Task<Result<AssistantInterpretation>> InterpretAsync(
            string text,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<AssistantPhotoAnalysis>> AnalyzePhotoAsync(
            AssistantPhotoContent photo,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<AssistantMealSuggestions>> SuggestMealsAsync(
            IReadOnlyList<AssistantFoodItem> items,
            AssistantMealOptions? options = null,
            CancellationToken cancellation_token = default)
        {
            Calls++;
            Received = items;
            ReceivedOptions = options;
            return Task.FromResult(result);
        }

        public Task<Result<string>> TranscribeAudioAsync(
            AssistantAudioContent audio,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();
    }
}
