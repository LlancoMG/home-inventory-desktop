using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantTextLoadHandlerTests
{
    private static readonly DateTimeOffset test_now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task StartFromTextAsync_WithDestination_ShowsPreviewWithoutWriting()
    {
        var inventory = new StubInventory();
        var (handler, conversations) = CreateHandler(inventory);

        var result = await handler.StartFromTextAsync(
            100,
            "Guardá leche en la heladera");

        Assert.True(result.IsSuccess);
        var reply = Assert.Single(result.Value!);
        Assert.Contains("Revisá antes de guardar", reply.Text);
        Assert.Contains("Destino: <b>Casa › Cocina › Heladera</b>", reply.Text);
        Assert.Contains("leche", reply.Text);
        Assert.Contains(AssistantText.save_label, reply.Buttons.Select(button => button.Label));
        Assert.Empty(inventory.CreatedItems);
        Assert.Equal(
            AssistantPendingStep.ConfirmTextLoad,
            conversations.GetOrCreate(100).Pending!.Step);
    }

    [Fact]
    public async Task HandleCallbackAsync_Confirm_SavesItemAndAsksOptionalFields()
    {
        var inventory = new StubInventory();
        var (handler, conversations) = CreateHandler(inventory);

        await handler.StartFromTextAsync(100, "Guardá leche en la heladera");
        var token = conversations.GetOrCreate(100).Pending!.Token;

        var result = await handler.HandleCallbackAsync(100, "tok:" + token);

        Assert.True(result.IsSuccess);
        var reply = Assert.Single(result.Value!);
        Assert.Contains("Guardé", reply.Text);
        Assert.Contains("¿Cuándo vence?", reply.Text);

        var created = Assert.Single(inventory.CreatedItems);
        Assert.Equal("leche", created.Name);
        Assert.Equal(1m, created.Quantity);
        Assert.Equal(inventory.FoodCategoryId, created.CategoryId);

        var pending = conversations.GetOrCreate(100).Pending!;
        Assert.Equal(AssistantPendingKind.OptionalDetails, pending.Kind);
        Assert.Equal(AssistantOptionalField.ExpiryDate, pending.OptionalField);
    }

    [Fact]
    public async Task StartFromTextAsync_WithQuantity_SavesItAndSkipsQuantityQuestion()
    {
        var inventory = new StubInventory();
        var (handler, conversations) = CreateHandler(inventory);

        var start = await handler.StartFromTextAsync(100, "Agregá 2 leches en la heladera");
        Assert.Contains("Cantidad: <b>2 unidades</b>", start.Value![0].Text);
        var token = conversations.GetOrCreate(100).Pending!.Token;
        await handler.HandleCallbackAsync(100, "tok:" + token);

        var created = Assert.Single(inventory.CreatedItems);
        Assert.Equal("leche", created.Name);
        Assert.Equal(2m, created.Quantity);
        Assert.Equal(UnitOfMeasure.Unit, created.Unit);

        var optional_token = conversations.GetOrCreate(100).Pending!.Token;
        await handler.HandleCallbackAsync(100, "tsk:" + optional_token);
        Assert.Equal(
            AssistantOptionalField.Description,
            conversations.GetOrCreate(100).Pending!.OptionalField);
    }

    [Fact]
    public async Task Rename_FromPreview_SavesWithNewName()
    {
        var inventory = new StubInventory();
        var (handler, _) = CreateHandler(inventory);

        var start = await handler.StartFromTextAsync(100, "Guardá leche en la heladera");
        var rename_button = start.Value![0].Buttons.First(button => button.Label == AssistantText.rename_label);
        Assert.StartsWith(AssistantTextLoadHandler.rename_prefix, rename_button.CallbackData);
        Assert.True(AssistantTextLoadHandler.IsTextCallback(rename_button.CallbackData));

        var prompt = await handler.HandleCallbackAsync(100, rename_button.CallbackData);
        Assert.Contains("Ahora se llama <b>leche</b>", prompt.Value![0].Text);

        var renamed = await handler.HandlePendingTextAsync(100, "Leche descremada");
        Assert.Contains("Cambié «leche» por «Leche descremada»", renamed.Value![0].Text);
        var preview = renamed.Value[1];
        Assert.Contains("<b>Leche descremada</b>", preview.Text);

        await handler.HandleCallbackAsync(
            100,
            preview.Buttons.First(button => button.Label == AssistantText.save_label).CallbackData);
        Assert.Equal("Leche descremada", Assert.Single(inventory.CreatedItems).Name);
    }

    [Fact]
    public async Task HandlePendingText_AppliesEveryOptionalField()
    {
        var inventory = new StubInventory();
        var (handler, conversations) = CreateHandler(inventory);

        await handler.StartFromTextAsync(100, "Guardá leche en la heladera");
        var token = conversations.GetOrCreate(100).Pending!.Token;
        await handler.HandleCallbackAsync(100, "tok:" + token);

        var quantity_step = await handler.HandlePendingTextAsync(100, "10/12/2026");
        var unit_chosen = await handler.HandleCallbackAsync(
            100,
            ButtonData(quantity_step.Value![0], "Litros (L)"));
        Assert.True(unit_chosen.IsSuccess);
        await handler.HandlePendingTextAsync(100, "2");
        await handler.HandlePendingTextAsync(100, "Leche entera");
        var category_step = await handler.HandlePendingTextAsync(100, "La Serenísima");
        await handler.HandleCallbackAsync(
            100,
            ButtonData(category_step.Value![0], "🏷️ Otros"));
        var last = await handler.HandlePendingTextAsync(100, "3");

        Assert.True(last.IsSuccess);
        Assert.Contains("Listo, artículo cargado", Assert.Single(last.Value!).Text);
        Assert.Equal(new DateOnly(2026, 12, 10), inventory.ExpiryDate);
        Assert.Equal(2m, inventory.Quantity);
        Assert.Equal(UnitOfMeasure.Liter, inventory.QuantityUnit);
        Assert.Equal("Leche entera", inventory.Description);
        Assert.Equal("La Serenísima", inventory.Brand);
        Assert.Equal(inventory.OtherCategoryId, inventory.CategoryId);
        Assert.Equal(3m, inventory.MinimumStock);
        Assert.Null(conversations.GetOrCreate(100).Pending);
    }

    [Fact]
    public async Task HandlePendingText_InvalidDate_KeepsSameField()
    {
        var inventory = new StubInventory();
        var (handler, conversations) = CreateHandler(inventory);

        await handler.StartFromTextAsync(100, "Guardá leche en la heladera");
        var token = conversations.GetOrCreate(100).Pending!.Token;
        await handler.HandleCallbackAsync(100, "tok:" + token);

        var result = await handler.HandlePendingTextAsync(100, "mañana");

        Assert.True(result.IsSuccess);
        Assert.Contains("No entendí la fecha", Assert.Single(result.Value!).Text);
        Assert.Null(inventory.ExpiryDate);
        Assert.Equal(
            AssistantOptionalField.ExpiryDate,
            conversations.GetOrCreate(100).Pending!.OptionalField);
    }

    [Fact]
    public async Task HandleCallbackAsync_SkipRepeatedly_FinishesWithoutWrites()
    {
        var inventory = new StubInventory();
        var (handler, conversations) = CreateHandler(inventory);

        await handler.StartFromTextAsync(100, "Guardá leche en la heladera");
        var token = conversations.GetOrCreate(100).Pending!.Token;
        await handler.HandleCallbackAsync(100, "tok:" + token);
        var optional_token = conversations.GetOrCreate(100).Pending!.Token;

        IReadOnlyList<AssistantReply> replies = [];
        for (var index = 0; index < 6; index++)
        {
            var result = await handler.HandleCallbackAsync(100, "tsk:" + optional_token);
            Assert.True(result.IsSuccess);
            replies = result.Value!;
        }

        Assert.Contains("Listo, artículo cargado", replies[0].Text);
        Assert.Null(conversations.GetOrCreate(100).Pending);
        Assert.Null(inventory.ExpiryDate);
        Assert.Null(inventory.Quantity);
        Assert.Null(inventory.Description);
        Assert.Null(inventory.Brand);
        Assert.Null(inventory.CategoryId);
        Assert.Null(inventory.MinimumStock);
    }

    [Fact]
    public async Task HandleCallbackAsync_Cancel_DoesNotSave()
    {
        var inventory = new StubInventory();
        var (handler, conversations) = CreateHandler(inventory);

        await handler.StartFromTextAsync(100, "Guardá leche en la heladera");
        var token = conversations.GetOrCreate(100).Pending!.Token;

        var result = await handler.HandleCallbackAsync(100, "tno:" + token);

        Assert.True(result.IsSuccess);
        Assert.Contains("Operación cancelada", Assert.Single(result.Value!).Text);
        Assert.Empty(inventory.CreatedItems);
        Assert.Null(conversations.GetOrCreate(100).Pending);
    }

    [Fact]
    public async Task OptionalFields_CategoryOffersOnlyButtonsAndRejectsTypedText()
    {
        var inventory = new StubInventory();
        var (handler, conversations) = CreateHandler(inventory);

        var category_reply = await SkipToCategoryAsync(handler, conversations);
        var labels = category_reply.Buttons.Select(button => button.Label).ToArray();
        Assert.Contains("¿Qué categoría tiene?", category_reply.Text);
        Assert.Contains("🏷️ Comida", labels);
        Assert.Contains("🏷️ Otros", labels);
        Assert.DoesNotContain(labels, label => label.Contains("escribir", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(labels.Length, labels.Distinct().Count());

        var typed = await handler.HandlePendingTextAsync(100, "Otros");
        Assert.True(typed.IsSuccess);
        Assert.StartsWith(AssistantText.icon_warning, typed.Value![0].Text);
        Assert.Null(inventory.CategoryId);
        Assert.Equal(
            AssistantOptionalField.Category,
            conversations.GetOrCreate(100).Pending!.OptionalField);

        var chosen = await handler.HandleCallbackAsync(
            100,
            ButtonData(category_reply, "🏷️ Otros"));

        Assert.True(chosen.IsSuccess);
        Assert.Equal(inventory.OtherCategoryId, inventory.CategoryId);
        Assert.Equal(
            AssistantOptionalField.MinimumStock,
            conversations.GetOrCreate(100).Pending!.OptionalField);
    }

    [Fact]
    public async Task OptionalFields_RepeatedCategoryNames_ShowOneButtonEach()
    {
        var inventory = new StubInventory();
        inventory.Categories.Add(new AssistantCategoryOption(inventory.FoodCategoryId, "Comida"));
        inventory.Categories.Add(new AssistantCategoryOption(inventory.OtherCategoryId, "Otros"));
        inventory.Categories.Add(new AssistantCategoryOption(Guid.NewGuid(), "otros"));
        var (handler, conversations) = CreateHandler(inventory);

        var category_reply = await SkipToCategoryAsync(handler, conversations);

        var category_labels = category_reply.Buttons
            .Where(button => button.Label.StartsWith(AssistantText.icon_category, StringComparison.Ordinal))
            .Select(button => button.Label)
            .ToArray();
        Assert.Equal(["🏷️ Comida", "🏷️ Otros"], category_labels);

        await handler.HandleCallbackAsync(100, ButtonData(category_reply, "🏷️ Otros"));
        Assert.Equal(inventory.OtherCategoryId, inventory.CategoryId);
    }

    [Fact]
    public async Task OptionalFields_ManyCategories_AreShownInPages()
    {
        var inventory = new StubInventory();
        var category_ids = new List<Guid>();
        for (var index = 1; index <= AssistantTextLoadHandler.maximum_category_buttons + 2; index++)
        {
            var id = Guid.NewGuid();
            category_ids.Add(id);
            inventory.Categories.Add(new AssistantCategoryOption(id, $"Categoría {index:00}"));
        }

        var (handler, conversations) = CreateHandler(inventory);

        var first_page = await SkipToCategoryAsync(handler, conversations);
        Assert.Contains("Página 1 de 2", first_page.Text);
        Assert.Equal(
            AssistantTextLoadHandler.maximum_category_buttons,
            first_page.Buttons.Count(button => button.Label.StartsWith(AssistantText.icon_category, StringComparison.Ordinal)));
        Assert.DoesNotContain(AssistantText.previous_page_label, first_page.Buttons.Select(button => button.Label));

        var second_page = await handler.HandleCallbackAsync(
            100,
            ButtonData(first_page, AssistantText.next_page_label));
        Assert.True(second_page.IsSuccess);
        var second_reply = second_page.Value![0];
        Assert.Contains("Página 2 de 2", second_reply.Text);
        Assert.Contains(AssistantText.previous_page_label, second_reply.Buttons.Select(button => button.Label));

        await handler.HandleCallbackAsync(100, ButtonData(second_reply, "🏷️ Categoría 10"));
        Assert.Equal(category_ids[^1], inventory.CategoryId);
    }

    [Fact]
    public async Task OptionalFields_QuantityOffersUnitsThenAcceptsNumber()
    {
        var inventory = new StubInventory();
        var (handler, conversations) = CreateHandler(inventory);

        await handler.StartFromTextAsync(100, "Guardá leche en la heladera");
        var setup_token = conversations.GetOrCreate(100).Pending!.Token;
        await handler.HandleCallbackAsync(100, "tok:" + setup_token);
        var token = conversations.GetOrCreate(100).Pending!.Token;

        var skipped_expiry = await handler.HandleCallbackAsync(100, "tsk:" + token);
        Assert.True(skipped_expiry.IsSuccess);
        var quantity_reply = skipped_expiry.Value![0];
        Assert.Contains("Unidades", quantity_reply.Buttons.Select(button => button.Label));
        Assert.Contains("Litros (L)", quantity_reply.Buttons.Select(button => button.Label));

        var typed_before_unit = await handler.HandlePendingTextAsync(100, "2 L");
        Assert.True(typed_before_unit.IsSuccess);
        Assert.StartsWith(AssistantText.icon_warning, typed_before_unit.Value![0].Text);
        Assert.Null(inventory.Quantity);

        var unit_chosen = await handler.HandleCallbackAsync(
            100,
            ButtonData(quantity_reply, "Litros (L)"));
        Assert.True(unit_chosen.IsSuccess);
        Assert.Contains("¿Cuánto hay?", unit_chosen.Value![0].Text);

        var quantity_entered = await handler.HandlePendingTextAsync(100, "1,5");

        Assert.True(quantity_entered.IsSuccess);
        Assert.Equal(1.5m, inventory.Quantity);
        Assert.Equal(UnitOfMeasure.Liter, inventory.QuantityUnit);
    }

    [Fact]
    public async Task OptionalFields_ChoiceFieldOffersOptionsAndSavesExtraData()
    {
        var inventory = new StubInventory();
        inventory.Categories.Add(
            new AssistantCategoryOption(inventory.FoodCategoryId, "Comida")
            {
                Fields =
                [
                    new AssistantCategoryField(
                        "tipo",
                        "Tipo",
                        CategoryFieldDataType.Choice,
                        ["Lácteos", "Congelados", "lácteos"])
                ]
            });
        inventory.Categories.Add(
            new AssistantCategoryOption(inventory.OtherCategoryId, "Otros"));
        var (handler, conversations) = CreateHandler(inventory);

        var category_reply = await SkipToCategoryAsync(handler, conversations);
        var food_chosen = await handler.HandleCallbackAsync(
            100,
            ButtonData(category_reply, "🏷️ Comida"));
        Assert.True(food_chosen.IsSuccess);
        var field_reply = food_chosen.Value![0];
        Assert.Contains("Tipo: elegí una opción", field_reply.Text);
        Assert.Single(field_reply.Buttons, button => button.Label == "Lácteos");
        Assert.DoesNotContain(field_reply.Buttons, button => button.Label == "lácteos");

        var typed = await handler.HandlePendingTextAsync(100, "Lácteos");
        Assert.True(typed.IsSuccess);
        Assert.StartsWith(AssistantText.icon_warning, typed.Value![0].Text);
        Assert.Null(inventory.ExtraData);

        var applied = await handler.HandleCallbackAsync(
            100,
            ButtonData(field_reply, "Lácteos"));

        Assert.True(applied.IsSuccess);
        Assert.NotNull(inventory.ExtraData);
        Assert.Equal("Lácteos", inventory.ExtraData["tipo"]);
    }

    private static async Task<AssistantReply> SkipToCategoryAsync(
        AssistantTextLoadHandler handler,
        AssistantConversationStore conversations)
    {
        await handler.StartFromTextAsync(100, "Guardá leche en la heladera");
        var setup_token = conversations.GetOrCreate(100).Pending!.Token;
        await handler.HandleCallbackAsync(100, "tok:" + setup_token);
        var token = conversations.GetOrCreate(100).Pending!.Token;

        // Omitir vencimiento, cantidad, descripción y marca hasta llegar a categoría.
        IReadOnlyList<AssistantReply> replies = [];
        for (var index = 0; index < 4; index++)
        {
            var skipped = await handler.HandleCallbackAsync(100, "tsk:" + token);
            Assert.True(skipped.IsSuccess);
            replies = skipped.Value!;
        }

        Assert.Equal(
            AssistantOptionalField.Category,
            conversations.GetOrCreate(100).Pending!.OptionalField);
        return replies[0];
    }

    private static string ButtonData(AssistantReply reply, string label) =>
        reply.Buttons.Single(button => button.Label == label).CallbackData;

    private static (AssistantTextLoadHandler Handler, AssistantConversationStore Conversations)
        CreateHandler(StubInventory inventory)
    {
        var conversations = new AssistantConversationStore();
        return (
            new AssistantTextLoadHandler(inventory, new StubClock(), conversations),
            conversations);
    }

    private sealed class StubClock : IClock
    {
        public DateTimeOffset UtcNow => test_now;
    }

    private sealed class StubInventory : IAssistantInventory
    {
        public Guid FoodCategoryId { get; } = Guid.NewGuid();

        public Guid OtherCategoryId { get; } = Guid.NewGuid();

        public List<AssistantCategoryOption> Categories { get; } = [];

        public Dictionary<string, string>? ExtraData { get; private set; }

        public List<AssistantNewItem> CreatedItems { get; } = [];

        public DateOnly? ExpiryDate { get; private set; }

        public decimal? Quantity { get; private set; }

        public UnitOfMeasure? QuantityUnit { get; private set; }

        public string? Description { get; private set; }

        public string? Brand { get; private set; }

        public Guid? CategoryId { get; private set; }

        public decimal? MinimumStock { get; private set; }

        public Task<Result<IReadOnlyList<AssistantItemMatch>>> SearchAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantItemMatch>>.Success([]));

        public Task<Result<IReadOnlyList<AssistantDestination>>> ListRecentDestinationsAsync(
            int limit,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success([
                new AssistantDestination(
                    Guid.NewGuid(),
                    "Heladera",
                    "Casa › Cocina › Heladera")
            ]));

        public Task<Result<IReadOnlyList<AssistantDestination>>> FindDestinationsAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success(
                query.Contains("heladera", StringComparison.OrdinalIgnoreCase)
                    ? [new AssistantDestination(
                        Guid.NewGuid(),
                        "Heladera",
                        "Casa › Cocina › Heladera")]
                    : []));

        public Task<Result<IReadOnlyList<AssistantCategoryOption>>> ListCategoriesAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantCategoryOption>>.Success(
                Categories.Count > 0
                    ? Categories
                    : [
                        new AssistantCategoryOption(FoodCategoryId, "Comida"),
                        new AssistantCategoryOption(OtherCategoryId, "Otros")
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
            Task.FromResult(Result<IReadOnlyList<AssistantFoodItem>>.Success([]));

        public Task<Result> UpdateItemAsync(
            AssistantItemUpdate update,
            CancellationToken cancellation_token = default)
        {
            Description = update.Description ?? Description;
            Brand = update.Brand ?? Brand;
            MinimumStock = update.MinimumStock ?? MinimumStock;
            if (update.ExtraData is { Count: > 0 })
            {
                ExtraData ??= new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);
                foreach (var pair in update.ExtraData)
                {
                    ExtraData[pair.Key] = pair.Value;
                }
            }

            return Task.FromResult(Result.Success());
        }

        public Task<Result> SetItemQuantityAsync(
            Guid item_id,
            decimal quantity,
            UnitOfMeasure unit,
            CancellationToken cancellation_token = default)
        {
            Quantity = quantity;
            QuantityUnit = unit;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> SetItemExpiryAsync(
            Guid item_id,
            DateOnly expiry_date,
            CancellationToken cancellation_token = default)
        {
            ExpiryDate = expiry_date;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> ChangeItemCategoryAsync(
            Guid item_id,
            Guid category_id,
            CancellationToken cancellation_token = default)
        {
            CategoryId = category_id;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> DeleteItemAsync(
            Guid item_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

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
            Task.FromResult(Result.Success());
    }
}
