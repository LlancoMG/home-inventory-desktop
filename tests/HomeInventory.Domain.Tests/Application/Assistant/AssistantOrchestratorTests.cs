using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantOrchestratorTests
{
    private static readonly DateTimeOffset test_now = new(2026, 12, 6, 18, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleAsync_HelpAndLoadCommands_ReturnsExpectedGuidance()
    {
        var orchestrator = CreateOrchestrator();

        var help = await orchestrator.HandleAsync(new AssistantInboundMessage(1, 100, 1, "/ayuda"));
        var load = await orchestrator.HandleAsync(new AssistantInboundMessage(2, 100, 1, "/cargar"));

        Assert.True(help.IsSuccess);
        Assert.Equal(AssistantQueryHandler.help_text, Assert.Single(help.Value!).Text);
        Assert.True(load.IsSuccess);
        Assert.Equal(AssistantPhotoLoadHandler.load_prompt_text, Assert.Single(load.Value!).Text);
    }

    [Fact]
    public async Task HandleAsync_SearchQueryAndPhotoFlow_RoutesBothWithoutInterference()
    {
        var alacena = new AssistantDestination(Guid.NewGuid(), "Alacena", "Casa › Cocina › Alacena");
        var inventory = new StubAssistantInventory(alacena)
        {
            Matches =
            [
                new AssistantItemMatch(
                    Guid.NewGuid(),
                    "Taladro",
                    "Herramientas",
                    "Casa › Garaje",
                    1m,
                    UnitOfMeasure.Unit,
                    0m,
                    [])
            ]
        };
        var orchestrator = CreateOrchestrator(inventory);

        var query = await orchestrator.HandleAsync(
            new AssistantInboundMessage(1, 100, 1, "¿Dónde está el taladro?"));
        Assert.True(query.IsSuccess);
        Assert.Contains("Ubicación: <b>Casa › Garaje", Assert.Single(query.Value!).Text);

        var photo_start = await orchestrator.HandleAsync(
            new AssistantInboundMessage(
                2,
                100,
                1,
                Photo: new AssistantPhoto("file-1", "u1", 100, "image/jpeg", 400, 400)));
        Assert.True(photo_start.IsSuccess);
        Assert.Contains("Fideos", photo_start.Value![0].Text);

        // Mientras espera destino, el texto libre resuelve el espacio buscado.
        var typed_dest = await orchestrator.HandleAsync(
            new AssistantInboundMessage(3, 100, 1, "Alacena"));
        Assert.True(typed_dest.IsSuccess);
        Assert.Contains("Revisá antes de guardar", typed_dest.Value![0].Text);
        Assert.Contains("Casa › Cocina › Alacena", typed_dest.Value[0].Text);

        var cancel = await orchestrator.HandleAsync(
            new AssistantInboundMessage(4, 100, 1, "/cancelar"));
        Assert.True(cancel.IsSuccess);
        Assert.Contains("Operación cancelada", cancel.Value![0].Text);
        Assert.Empty(inventory.CreatedItems);
    }

    [Fact]
    public async Task HandleAsync_QueryAndPhotoCallbacks_RoutesToCorrectHandler()
    {
        var alacena = new AssistantDestination(Guid.NewGuid(), "Alacena", "Casa › Cocina › Alacena");
        var inventory = new StubAssistantInventory(alacena)
        {
            Matches =
            [
                new AssistantItemMatch(Guid.NewGuid(), "Leche entera", "Comida", "Casa › Cocina › Heladera", 1m, UnitOfMeasure.Liter, 0m, []),
                new AssistantItemMatch(Guid.NewGuid(), "Leche descremada", "Comida", "Casa › Cocina › Heladera", 2m, UnitOfMeasure.Liter, 0m, [])
            ]
        };
        var orchestrator = CreateOrchestrator(inventory);

        var search = await orchestrator.HandleAsync(
            new AssistantInboundMessage(1, 100, 1, "/buscar leche"));
        var match_button = search.Value![0].Buttons[0];
        var detail = await orchestrator.HandleAsync(
            new AssistantInboundMessage(2, 100, 1, CallbackData: match_button.CallbackData));
        Assert.True(detail.IsSuccess);
        Assert.Contains("Leche entera", detail.Value![0].Text);

        var photo = await orchestrator.HandleAsync(
            new AssistantInboundMessage(
                3,
                100,
                1,
                Photo: new AssistantPhoto("file-1", "u1", 100, "image/jpeg", 400, 400)));
        var dest_button = photo.Value![0].Buttons.First(b => b.Label == "📍 Alacena");
        var preview = await orchestrator.HandleAsync(
            new AssistantInboundMessage(4, 100, 1, CallbackData: dest_button.CallbackData));
        Assert.True(preview.IsSuccess);
        Assert.Contains("Revisá antes de guardar", preview.Value![0].Text);
    }

    [Fact]
    public async Task HandleAsync_ModelUnauthorized_PropagatesFailureInsteadOfSwallowing()
    {
        var model = new StubAssistantModel
        {
            PhotoResult = Result<AssistantPhotoAnalysis>.Failure(AssistantModelErrors.Unauthorized)
        };
        var orchestrator = CreateOrchestrator(model: model);

        var result = await orchestrator.HandleAsync(
            new AssistantInboundMessage(
                1,
                100,
                1,
                Photo: new AssistantPhoto("file-1", "u1", 100, "image/jpeg", 400, 400)));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.Unauthorized", result.Error!.Code);
    }

    [Fact]
    public async Task HandleAsync_ExpiryQuestion_ListsExpiringLots()
    {
        var inventory = new StubAssistantInventory(
            new AssistantDestination(Guid.NewGuid(), "Alacena", "Casa › Cocina › Alacena"));
        inventory.ExpiringLots.Add(new AssistantExpiringLot(
            "Leche",
            1m,
            HomeInventory.Domain.Items.UnitOfMeasure.Liter,
            new DateOnly(2026, 12, 10),
            "Casa > Cocina > Heladera"));
        var orchestrator = CreateOrchestrator(inventory);

        var natural = await orchestrator.HandleAsync(
            new AssistantInboundMessage(1, 100, 1, "¿Qué se vence esta semana?"));
        Assert.True(natural.IsSuccess);
        Assert.Contains("<b>Leche</b>", natural.Value![0].Text);
        Assert.Equal(7, inventory.RequestedExpiryDays);

        var command = await orchestrator.HandleAsync(
            new AssistantInboundMessage(2, 100, 1, "/vencimientos"));
        Assert.True(command.IsSuccess);
        Assert.Contains("Por vencer (1)", command.Value![0].Text);
        Assert.Null(inventory.RequestedExpiryDays);
    }

    [Fact]
    public async Task HandleAsync_TextLoadAndMealCommands_RouteToNewHandlers()
    {
        var orchestrator = CreateOrchestrator();

        var load = await orchestrator.HandleAsync(
            new AssistantInboundMessage(1, 100, 1, "Guardá leche en la alacena"));
        Assert.True(load.IsSuccess);
        Assert.Contains("Revisá antes de guardar", load.Value![0].Text);

        var cancel = await orchestrator.HandleAsync(
            new AssistantInboundMessage(2, 100, 1, "/cancelar"));
        Assert.True(cancel.IsSuccess);

        var meal = await orchestrator.HandleAsync(
            new AssistantInboundMessage(3, 100, 1, "/comidas"));
        Assert.True(meal.IsSuccess);
        Assert.Contains("Tortilla", meal.Value![0].Text);
    }

    [Fact]
    public async Task HandleAsync_VoiceMessage_UsesTranscriptionAsText()
    {
        var orchestrator = CreateOrchestrator();

        var result = await orchestrator.HandleAsync(
            new AssistantInboundMessage(
                1,
                100,
                1,
                Voice: new AssistantVoice("voice-1", "u1", 1024, 5, "audio/ogg")));

        Assert.True(result.IsSuccess);
        Assert.StartsWith(AssistantText.icon_voice + " Entendí:", result.Value![0].Text);
        Assert.Contains("Revisá antes de guardar", result.Value[1].Text);
        Assert.Contains("Alacena", result.Value[1].Text);
    }

    [Fact]
    public async Task HandleAsync_DeleteRequest_AsksForConfirmationAndDeletes()
    {
        var inventory = new StubAssistantInventory(
            new AssistantDestination(Guid.NewGuid(), "Alacena", "Casa › Cocina › Alacena"))
        {
            Matches =
            [
                new AssistantItemMatch(
                    Guid.NewGuid(),
                    "Taladro",
                    "Herramientas",
                    "Casa › Garaje",
                    1m,
                    UnitOfMeasure.Unit,
                    0m,
                    [])
            ]
        };
        var orchestrator = CreateOrchestrator(inventory);

        var start = await orchestrator.HandleAsync(
            new AssistantInboundMessage(1, 100, 1, "Eliminá el taladro"));
        Assert.True(start.IsSuccess);
        Assert.Contains("¿Eliminar «Taladro»?", start.Value![0].Text);
        var confirm = start.Value![0].Buttons.Single(
            button => button.Label == AssistantText.confirm_delete_label);

        var confirmed = await orchestrator.HandleAsync(
            new AssistantInboundMessage(2, 100, 1, CallbackData: confirm.CallbackData));

        Assert.True(confirmed.IsSuccess);
        Assert.Contains("Eliminé «Taladro»", confirmed.Value![0].Text);
        Assert.Single(inventory.DeletedItemIds);
    }

    [Fact]
    public async Task HandleAsync_NotificationsCommand_AnswersRightAwayAndExplainsErrors()
    {
        var inventory = new StubAssistantInventory(
            new AssistantDestination(Guid.NewGuid(), "Alacena", "Casa › Cocina › Alacena"));
        var orchestrator = CreateOrchestrator(inventory);

        var empty = await orchestrator.HandleAsync(new AssistantInboundMessage(1, 100, 1, "/avisos"));
        Assert.Contains("No tenés avisos pendientes", empty.Value![0].Text);

        inventory.NotificationsFailure = Result.Failure(AssistantModelErrors.Unavailable);
        var offline = await orchestrator.HandleAsync(new AssistantInboundMessage(2, 100, 1, "mandame los avisos"));
        Assert.True(offline.IsSuccess);
        Assert.Contains("Sin conexión con el asistente", offline.Value![0].Text);
    }

    [Fact]
    public async Task HandleAsync_WrittenList_StartsMultiItemLoadWithEachPlaceButton()
    {
        var inventory = new StubAssistantInventory(
            new AssistantDestination(Guid.NewGuid(), "Alacena", "Casa › Cocina › Alacena"));
        var orchestrator = CreateOrchestrator(inventory);

        var start = await orchestrator.HandleAsync(
            new AssistantInboundMessage(1, 100, 1, "Guardá leche, arroz y fideos"));

        Assert.Contains("Anoté 3 artículos", start.Value![0].Text);
        var each = start.Value[^1].Buttons.Single(button => button.Label == AssistantText.each_place_label);
        var per_item = await orchestrator.HandleAsync(
            new AssistantInboundMessage(2, 100, 1, CallbackData: each.CallbackData));
        Assert.Contains("Lugar de cada artículo (1 de 3)", per_item.Value![0].Text);

        var single = await orchestrator.HandleAsync(new AssistantInboundMessage(3, 100, 1, "/cancelar"));
        Assert.True(single.IsSuccess);
        var one_item = await orchestrator.HandleAsync(
            new AssistantInboundMessage(4, 100, 1, "Guardá leche"));
        Assert.DoesNotContain("Anoté", one_item.Value![0].Text);
    }

    [Fact]
    public async Task HandleAsync_LoanPhrase_RoutesButtonsAndBlocksOtherOperations()
    {
        var inventory = new StubAssistantInventory(
            new AssistantDestination(Guid.NewGuid(), "Alacena", "Casa › Cocina › Alacena"))
        {
            Matches =
            [
                new AssistantItemMatch(
                    Guid.NewGuid(),
                    "Taladro",
                    "Herramientas",
                    "Casa › Garaje",
                    1m,
                    UnitOfMeasure.Unit,
                    0m,
                    [new AssistantItemLot(Guid.NewGuid(), Guid.NewGuid(), "Casa › Garaje", 1m, null)])
            ]
        };
        var orchestrator = CreateOrchestrator(inventory);

        var start = await orchestrator.HandleAsync(
            new AssistantInboundMessage(1, 100, 1, "Prestale el taladro a Juan"));
        Assert.Contains("¿Para cuándo te lo devuelven?", start.Value![0].Text);

        var blocked = await orchestrator.HandleAsync(
            new AssistantInboundMessage(2, 100, 1, "/prestar martillo"));
        Assert.Contains(AssistantErrors.OperationInProgress.Message, blocked.Value![0].Text);

        var confirmation = await orchestrator.HandleAsync(
            new AssistantInboundMessage(3, 100, 1, CallbackData: start.Value![0].Buttons[0].CallbackData));
        Assert.Contains("¿Prestar «Taladro»?", confirmation.Value![0].Text);

        var cancelled = await orchestrator.HandleAsync(
            new AssistantInboundMessage(4, 100, 1, "/cancelar"));
        Assert.Contains("No se prestó nada", cancelled.Value![0].Text);
    }

    private static AssistantOrchestrator CreateOrchestrator(
        StubAssistantInventory? inventory = null,
        StubAssistantModel? model = null)
    {
        var inv = inventory ?? new StubAssistantInventory(
            new AssistantDestination(Guid.NewGuid(), "Alacena", "Casa › Cocina › Alacena"));
        var mdl = model ?? new StubAssistantModel();
        var clock = new StubClock(test_now);
        var conversations = new AssistantConversationStore();
        var query_handler = new AssistantQueryHandler(inv, mdl, clock);
        var photo_handler = new AssistantPhotoLoadHandler(
            new StubTelegramGateway(),
            new StubPhotoSanitizer(),
            mdl,
            inv,
            clock,
            conversations);
        var text_handler = new AssistantTextLoadHandler(inv, clock, conversations);
        var meal_handler = new AssistantMealHandler(inv, mdl);
        var action_handler = new AssistantItemActionHandler(inv, clock);
        var voice_handler = new AssistantVoiceHandler(new StubTelegramGateway(), mdl);
        return new AssistantOrchestrator(
            query_handler,
            photo_handler,
            text_handler,
            meal_handler,
            action_handler,
            voice_handler,
            new AssistantExpiryHandler(inv),
            new AssistantLoanHandler(inv, clock));
    }

    private sealed class StubClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class StubTelegramGateway : ITelegramGateway
    {
        public Task<Result> DeleteWebhookAsync(CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result<IReadOnlyList<AssistantInboundMessage>>> GetUpdatesAsync(
            TimeSpan timeout,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantInboundMessage>>.Success([]));

        public Task<Result> SendMessageAsync(
            long chat_id,
            AssistantReply reply,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> AnswerCallbackQueryAsync(
            string callback_query_id,
            string? text = null,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result<AssistantPhotoContent>> DownloadPhotoAsync(
            string file_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantPhotoContent>.Success(
                new AssistantPhotoContent([1, 2, 3], "image/jpeg")));

        public Task<Result<AssistantAudioContent>> DownloadVoiceAsync(
            string file_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantAudioContent>.Success(
                new AssistantAudioContent([1, 2, 3], "audio/ogg")));
    }

    private sealed class StubPhotoSanitizer : IAssistantPhotoSanitizer
    {
        public Result<AssistantPhotoContent> Sanitize(AssistantPhotoContent raw_photo) =>
            Result<AssistantPhotoContent>.Success(
                new AssistantPhotoContent([4, 5, 6], "image/jpeg"));
        public List<AssistantBoundingBox> CropRequests { get; } = [];

        public Result<AssistantPhotoContent> Crop(
            AssistantPhotoContent sanitized_photo,
            AssistantBoundingBox box)
        {
            CropRequests.Add(box);
            return Result<AssistantPhotoContent>.Success(
                new AssistantPhotoContent([7, 7, 7], "image/jpeg"));
        }

    }

    private sealed class StubAssistantModel : IAssistantModel
    {
        public Result<AssistantPhotoAnalysis> PhotoResult { get; set; } =
            Result<AssistantPhotoAnalysis>.Success(new AssistantPhotoAnalysis([
                new AssistantDetectedItem("Fideos", "Comida", null, 1m, "package", Confidence: 0.9m)
            ]));

        public Task<Result<AssistantInterpretation>> InterpretAsync(
            string text,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantInterpretation>.Success(
                new AssistantInterpretation(AssistantIntent.Unknown, text)));

        public Task<Result<AssistantPhotoAnalysis>> AnalyzePhotoAsync(
            AssistantPhotoContent photo,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(PhotoResult);

        public Task<Result<AssistantMealSuggestions>> SuggestMealsAsync(
            IReadOnlyList<AssistantFoodItem> items,
            AssistantMealOptions? options = null,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantMealSuggestions>.Success(
                new AssistantMealSuggestions([
                    new AssistantMealSuggestion(
                        "Tortilla",
                        "Batí los huevos y cociná con las verduras.",
                        ["huevos", "verduras"],
                        ["sal"])
                ])));

        public Task<Result<string>> TranscribeAudioAsync(
            AssistantAudioContent audio,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<string>.Success("Guardá leche en la alacena"));
    }

    private sealed class StubAssistantInventory(AssistantDestination destination) : IAssistantInventory
    {
        public IReadOnlyList<AssistantItemMatch> Matches { get; set; } = [];

        public List<AssistantNewItem> CreatedItems { get; } = [];

        public List<Guid> DeletedItemIds { get; } = [];

        public List<(Guid ItemId, Guid SpaceId)> MovedItems { get; } = [];

        public Task<Result<IReadOnlyList<AssistantItemMatch>>> SearchAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantItemMatch>>.Success(Matches));

        public Task<Result<IReadOnlyList<AssistantDestination>>> ListRecentDestinationsAsync(
            int limit,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success([destination]));

        public Task<Result<IReadOnlyList<AssistantDestination>>> FindDestinationsAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success(
                destination.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    ? [destination]
                    : []));

        public Task<Result<IReadOnlyList<AssistantCategoryOption>>> ListCategoriesAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantCategoryOption>>.Success([
                new(Guid.NewGuid(), "Comida"),
                new(Guid.NewGuid(), "Otros")
            ]));

        public Task<Result<Guid>> CreateItemAsync(
            AssistantNewItem item,
            CancellationToken cancellation_token = default)
        {
            CreatedItems.Add(item);
            return Task.FromResult(Result<Guid>.Success(Guid.NewGuid()));
        }

        public Task<Result> AddStockAsync(
            AssistantStockAddition addition,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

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
            Task.FromResult(Result<IReadOnlyList<AssistantFoodItem>>.Success([
                new AssistantFoodItem("Huevos", 6m, UnitOfMeasure.Unit, null),
                new AssistantFoodItem("Verduras", 1m, UnitOfMeasure.Kilogram, null)
            ]));

        public Task<Result> UpdateItemAsync(
            AssistantItemUpdate update,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> SetItemQuantityAsync(
            Guid item_id,
            decimal quantity,
            UnitOfMeasure unit,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> SetItemExpiryAsync(
            Guid item_id,
            DateOnly expiry_date,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> ChangeItemCategoryAsync(
            Guid item_id,
            Guid category_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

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
