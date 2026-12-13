using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantQueryHandlerTests
{
    private static readonly DateTimeOffset test_now =
        new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("¿Dónde está el taladro?", true)]
    [InlineData("¿Cuánta leche queda?", true)]
    [InlineData("/buscar taladro", true)]
    [InlineData("/stock leche", true)]
    [InlineData("/ayuda", false)]
    [InlineData("/cancelar", false)]
    [InlineData("/cargar", false)]
    [InlineData("", false)]
    public void CanHandle_OnlyQueries_ReturnsExpected(string text, bool expected)
    {
        var handler = CreateHandler(new StubAssistantInventory());

        Assert.Equal(expected, handler.CanHandle(text));
    }

    [Fact]
    public async Task AnswerAsync_NoMatchesAndGeminiRateLimited_ExplainsWhyGeminiWasNotUsed()
    {
        var model = new StubAssistantModel
        {
            ResultFactory = _ => Result<AssistantInterpretation>.Failure(
                AssistantModelErrors.RateLimited)
        };
        var handler = CreateHandler(new StubAssistantInventory(), model);

        var result = await handler.AnswerAsync(100, "¿Dónde dejé la perforadora?");

        Assert.True(result.IsSuccess);
        Assert.Contains("No encontré «perforadora»", result.Value!.Text);
        Assert.Contains("No pude consultar a Gemini", result.Value.Text);
        Assert.Contains(AssistantModelErrors.RateLimited.Message, result.Value.Text);
    }

    [Fact]
    public async Task AnswerAsync_NoMatchesAndInvalidGeminiAnswer_DoesNotBlameTheService()
    {
        var model = new StubAssistantModel
        {
            ResultFactory = _ => Result<AssistantInterpretation>.Failure(
                AssistantModelErrors.InvalidResponse)
        };
        var handler = CreateHandler(new StubAssistantInventory(), model);

        var result = await handler.AnswerAsync(100, "¿Dónde dejé la perforadora?");

        Assert.True(result.IsSuccess);
        Assert.Contains("No encontré «perforadora»", result.Value!.Text);
        Assert.DoesNotContain("No pude consultar a Gemini", result.Value.Text);
    }

    [Fact]
    public async Task AnswerAsync_SingleMatch_ReturnsLocationDetailWithoutModel()
    {
        var inventory = new StubAssistantInventory
        {
            SearchResult = _ => Matches(CreateMatch(minimum: 3m, total: 2m))
        };
        var model = new StubAssistantModel();
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(100, "¿Dónde está el taladro?");

        Assert.True(result.IsSuccess);
        var reply = result.Value!;
        Assert.Contains("Taladro", reply.Text);
        Assert.Contains("Categoría: <b>Herramientas</b>", reply.Text);
        Assert.Contains("Ubicación: <b>Casa › Garaje › Estante 1</b>", reply.Text);
        Assert.Contains("Cantidad: <b>2 unidades</b>", reply.Text);
        Assert.Contains("<b>Stock bajo</b>: el mínimo es 3 unidades.", reply.Text);
        Assert.Empty(reply.Buttons);
        Assert.Equal(["taladro"], inventory.Queries);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task AnswerAsync_StockCommand_ReturnsLotsExpiriesAndMinimum()
    {
        var match = CreateMatch(
            "Leche",
            "Lácteos",
            "Casa > Cocina > Heladera",
            3m,
            UnitOfMeasure.Liter,
            4m,
            [
                CreateLot("Casa > Cocina > Heladera", 1m, new DateOnly(2026, 12, 20)),
                CreateLot("Casa > Cocina > Alacena", 2m, new DateOnly(2026, 12, 25))
            ]);
        var inventory = new StubAssistantInventory
        {
            SearchResult = _ => Matches(match)
        };
        var handler = CreateHandler(inventory);

        var result = await handler.AnswerAsync(100, "/stock leche");

        Assert.True(result.IsSuccess);
        var text = result.Value!.Text;
        Assert.Contains("Cantidad: <b>3 L</b>", text);
        Assert.Contains("<b>Lotes</b>", text);
        Assert.Contains(
            "• 1 L en Casa › Cocina › Heladera · 📅 vence 20/12/2026",
            text);
        Assert.Contains(
            "• 2 L en Casa › Cocina › Alacena · 📅 vence 25/12/2026",
            text);
        Assert.Contains("<b>Stock bajo</b>: el mínimo es 4 L.", text);
        Assert.Equal(["leche"], inventory.Queries);
    }

    [Fact]
    public async Task AnswerAsync_MultipleMatches_ReturnsFiveButtonsAndResolvesSelection()
    {
        var matches = Enumerable.Range(1, 6)
            .Select(index => CreateMatch(
                $"Artículo {index}",
                location: $"Casa > Depósito > Caja {index}"))
            .ToArray();
        var inventory = new StubAssistantInventory
        {
            SearchResult = _ => Matches(matches)
        };
        var store = new AssistantQueryStore();
        var handler = CreateHandler(inventory, store: store);

        var result = await handler.AnswerAsync(100, "artículo");

        Assert.True(result.IsSuccess);
        var reply = result.Value!;
        Assert.Contains(
            "Encontré 6 coincidencias (muestro 5)",
            reply.Text);
        Assert.Equal(5, reply.Buttons.Count);
        Assert.All(
            reply.Buttons,
            button => Assert.StartsWith(
                AssistantQueryHandler.callback_prefix,
                button.CallbackData));
        Assert.Equal(
            5,
            reply.Buttons.Select(button => button.CallbackData).Distinct().Count());
        Assert.Equal(1, store.Count);

        var selection = await handler.SelectAsync(
            100,
            reply.Buttons[0].CallbackData);

        Assert.True(selection.IsSuccess);
        Assert.Contains("Artículo 1", selection.Value!.Text);
        Assert.DoesNotContain("Lotes:", selection.Value.Text);
        Assert.Empty(selection.Value.Buttons);
    }

    [Fact]
    public async Task AnswerAsync_NoDeterministicMatch_UsesModelQuery()
    {
        var inventory = new StubAssistantInventory
        {
            SearchResult = query => query == "perforadora"
                ? Matches(CreateMatch("Perforadora"))
                : Matches()
        };
        var model = new StubAssistantModel
        {
            ResultFactory = _ => Interpret(
                AssistantIntent.FindItem,
                "perforadora",
                ["taladro eléctrico"])
        };
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(
            100,
            "¿Dónde está el taladro?");

        Assert.True(result.IsSuccess);
        Assert.Contains("Perforadora", result.Value!.Text);
        Assert.Equal(["taladro", "perforadora"], inventory.Queries);
        Assert.Equal(["¿Dónde está el taladro?"], model.Inputs);
    }

    [Fact]
    public async Task AnswerAsync_ModelQueryWithoutResults_TriesSynonyms()
    {
        var inventory = new StubAssistantInventory
        {
            SearchResult = query => query == "pincel"
                ? Matches(CreateMatch("Pincel"))
                : Matches()
        };
        var model = new StubAssistantModel
        {
            ResultFactory = _ => Interpret(
                AssistantIntent.FindItem,
                "brocha",
                ["pincel"])
        };
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(100, "cepillo");

        Assert.True(result.IsSuccess);
        Assert.Contains("Pincel", result.Value!.Text);
        Assert.Equal(["cepillo", "brocha", "pincel"], inventory.Queries);
    }

    [Fact]
    public async Task AnswerAsync_ModelIntentOverridesDetectedIntent()
    {
        var stock_match = CreateMatch(
            "Leche entera",
            "Lácteos",
            "Casa > Cocina > Heladera",
            2m,
            UnitOfMeasure.Liter,
            1m,
            [CreateLot("Casa > Cocina > Heladera", 2m, null)]);
        var inventory = new StubAssistantInventory
        {
            SearchResult = query => query == "leche entera"
                ? Matches(stock_match)
                : Matches()
        };
        var model = new StubAssistantModel
        {
            ResultFactory = _ => Interpret(
                AssistantIntent.CheckStock,
                "leche entera")
        };
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(100, "leche");

        Assert.True(result.IsSuccess);
        Assert.Contains("<b>Lotes</b>", result.Value!.Text);
        Assert.Equal(["leche", "leche entera"], inventory.Queries);
    }

    [Fact]
    public async Task AnswerAsync_ExplicitCommand_DoesNotOverrideIntentWithModel()
    {
        var inventory = new StubAssistantInventory
        {
            SearchResult = query => query == "taladro eléctrico"
                ? Matches(CreateMatch("Taladro eléctrico"))
                : Matches()
        };
        var model = new StubAssistantModel
        {
            ResultFactory = _ => Interpret(
                AssistantIntent.CheckStock,
                "taladro eléctrico")
        };
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(100, "/buscar taladro");

        Assert.True(result.IsSuccess);
        Assert.Contains("Taladro eléctrico", result.Value!.Text);
        Assert.DoesNotContain("Lotes:", result.Value.Text);
        Assert.Equal(["taladro", "taladro eléctrico"], inventory.Queries);
    }

    [Theory]
    [InlineData("/buscar", "¿Qué artículo querés buscar?")]
    [InlineData("/stock", "¿De qué artículo querés saber el stock?")]
    public async Task AnswerAsync_CommandWithoutArgument_AsksForArticleWithoutModel(
        string text,
        string expected)
    {
        var inventory = new StubAssistantInventory();
        var model = new StubAssistantModel();
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(100, text);

        Assert.True(result.IsSuccess);
        Assert.Contains(expected, result.Value!.Text);
        Assert.Empty(inventory.Queries);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task AnswerAsync_NoResults_ReturnsSuggestionWithoutWriting()
    {
        var inventory = new StubAssistantInventory();
        var model = new StubAssistantModel();
        var store = new AssistantQueryStore();
        var handler = CreateHandler(inventory, model, store: store);

        var result = await handler.AnswerAsync(
            100,
            "¿Dónde está el taladro?");

        Assert.True(result.IsSuccess);
        var reply = result.Value!;
        Assert.Contains("No encontré «taladro»", reply.Text);
        Assert.Contains("/cargar", reply.Text);
        Assert.Empty(reply.Buttons);
        Assert.Equal(0, store.Count);
        Assert.Equal(1, model.Calls);
    }

    [Fact]
    public async Task AnswerAsync_ModelUnavailable_FallsBackToNotFound()
    {
        var inventory = new StubAssistantInventory();
        var model = new StubAssistantModel
        {
            ResultFactory = _ => Result<AssistantInterpretation>.Failure(
                AssistantModelErrors.Unavailable)
        };
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(100, "taladro");

        Assert.True(result.IsSuccess);
        Assert.Contains("No encontré «taladro»", result.Value!.Text);
    }

    [Fact]
    public async Task AnswerAsync_InventoryFailure_ReturnsFailure()
    {
        var error = new Error(
            "Inventory.Unavailable",
            "No se pudo consultar.",
            ErrorType.Unavailable);
        var inventory = new StubAssistantInventory
        {
            SearchResult = _ => Result<IReadOnlyList<AssistantItemMatch>>.Failure(error)
        };
        var model = new StubAssistantModel();
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(100, "taladro");

        Assert.True(result.IsFailure);
        Assert.Equal("Inventory.Unavailable", result.Error!.Code);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task AnswerAsync_HelpCommand_ReturnsNotAQuery()
    {
        var inventory = new StubAssistantInventory();
        var handler = CreateHandler(inventory);

        var result = await handler.AnswerAsync(100, "/ayuda");

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.NotAQuery", result.Error!.Code);
        Assert.Empty(inventory.Queries);
    }

    [Fact]
    public async Task AnswerAsync_GreetingWithHelpIntent_ReturnsHelpText()
    {
        var inventory = new StubAssistantInventory();
        var model = new StubAssistantModel
        {
            ResultFactory = _ => Interpret(AssistantIntent.Help, "")
        };
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(100, "hola");

        Assert.True(result.IsSuccess);
        Assert.Contains("/buscar", result.Value!.Text);
        Assert.Empty(inventory.Queries);
        Assert.Equal(1, model.Calls);
    }

    [Fact]
    public async Task AnswerAsync_LoadFromPhotoIntent_ReturnsPhotoGuidance()
    {
        var inventory = new StubAssistantInventory();
        var model = new StubAssistantModel
        {
            ResultFactory = _ => Interpret(AssistantIntent.LoadFromPhoto, "")
        };
        var handler = CreateHandler(inventory, model);

        var result = await handler.AnswerAsync(100, "quiero cargar leche");

        Assert.True(result.IsSuccess);
        Assert.Contains("Mandame una foto", result.Value!.Text);
        Assert.Contains("/cargar", result.Value.Text);
    }

    [Fact]
    public async Task SelectAsync_ExpiredToken_ReturnsInvalidToken()
    {
        var inventory = new StubAssistantInventory
        {
            SearchResult = _ => Matches(
                CreateMatch("Taladro"),
                CreateMatch("Martillo"))
        };
        var clock = new StubClock();
        var store = new AssistantQueryStore();
        var handler = CreateHandler(inventory, clock: clock, store: store);
        var reply = (await handler.AnswerAsync(100, "herramienta")).Value!;

        clock.UtcNow = test_now
            .Add(AssistantQueryHandler.match_lifetime)
            .Add(TimeSpan.FromSeconds(1));
        var selection = await handler.SelectAsync(
            100,
            reply.Buttons[0].CallbackData);

        Assert.True(selection.IsFailure);
        Assert.Equal("Assistant.InvalidToken", selection.Error!.Code);
        Assert.Equal(0, store.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("confirm:abc")]
    [InlineData("match:no-existe")]
    public async Task SelectAsync_InvalidCallbackData_ReturnsInvalidToken(string? data)
    {
        var handler = CreateHandler(new StubAssistantInventory());

        var selection = await handler.SelectAsync(100, data);

        Assert.True(selection.IsFailure);
        Assert.Equal("Assistant.InvalidToken", selection.Error!.Code);
    }

    [Fact]
    public async Task AnswerAsync_SingleMatch_InvalidatesPreviousButtons()
    {
        var inventory = new StubAssistantInventory
        {
            SearchResult = _ => Matches(
                CreateMatch("Taladro"),
                CreateMatch("Martillo"))
        };
        var store = new AssistantQueryStore();
        var handler = CreateHandler(inventory, store: store);
        var first = (await handler.AnswerAsync(100, "herramienta")).Value!;
        var old_button = first.Buttons[0].CallbackData;

        inventory.SearchResult = _ => Matches(CreateMatch("Destornillador"));
        var second = await handler.AnswerAsync(100, "destornillador");
        var selection = await handler.SelectAsync(100, old_button);

        Assert.True(second.IsSuccess);
        Assert.True(selection.IsFailure);
        Assert.Equal("Assistant.InvalidToken", selection.Error!.Code);
        Assert.Equal(0, store.Count);
    }

    private static AssistantQueryHandler CreateHandler(
        StubAssistantInventory inventory,
        StubAssistantModel? model = null,
        StubClock? clock = null,
        AssistantQueryStore? store = null) =>
        new(
            inventory,
            model ?? new StubAssistantModel(),
            clock ?? new StubClock(),
            store);

    private static Result<IReadOnlyList<AssistantItemMatch>> Matches(
        params AssistantItemMatch[] matches) =>
        Result<IReadOnlyList<AssistantItemMatch>>.Success(matches);

    private static Result<AssistantInterpretation> Interpret(
        AssistantIntent intent,
        string query,
        IReadOnlyList<string>? synonyms = null) =>
        Result<AssistantInterpretation>.Success(
            new AssistantInterpretation(intent, query, synonyms));

    private static AssistantItemMatch CreateMatch(
        string name = "Taladro",
        string category = "Herramientas",
        string location = "Casa > Garaje > Estante 1",
        decimal total = 2m,
        UnitOfMeasure unit = UnitOfMeasure.Unit,
        decimal minimum = 1m,
        IReadOnlyList<AssistantItemLot>? lots = null) =>
        new(
            Guid.NewGuid(),
            name,
            category,
            location,
            total,
            unit,
            minimum,
            lots ?? [CreateLot(location, total, null)]);

    private static AssistantItemLot CreateLot(
        string path,
        decimal quantity,
        DateOnly? expiry) =>
        new(Guid.NewGuid(), Guid.NewGuid(), path, quantity, expiry);

    private sealed class StubClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = test_now;
    }

    private sealed class StubAssistantInventory : IAssistantInventory
    {
        public Func<string, Result<IReadOnlyList<AssistantItemMatch>>> SearchResult
        {
            get;
            set;
        } = _ => Matches();

        public List<string> Queries { get; } = [];

        public Task<Result<IReadOnlyList<AssistantItemMatch>>> SearchAsync(
            string query,
            CancellationToken cancellation_token = default)
        {
            Queries.Add(query);
            return Task.FromResult(SearchResult(query));
        }

        public Task<Result<IReadOnlyList<AssistantDestination>>>
            ListRecentDestinationsAsync(
                int limit,
                CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<IReadOnlyList<AssistantDestination>>>
            FindDestinationsAsync(
                string query,
                CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<IReadOnlyList<AssistantCategoryOption>>>
            ListCategoriesAsync(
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

    private sealed class StubAssistantModel : IAssistantModel
    {
        public Func<string, Result<AssistantInterpretation>> ResultFactory { get; set; } =
            _ => Result<AssistantInterpretation>.Failure(
                AssistantModelErrors.Unavailable);

        public int Calls { get; private set; }

        public List<string> Inputs { get; } = [];

        public Task<Result<AssistantInterpretation>> InterpretAsync(
            string text,
            CancellationToken cancellation_token = default)
        {
            Calls++;
            Inputs.Add(text);
            return Task.FromResult(ResultFactory(text));
        }

        public Task<Result<AssistantPhotoAnalysis>> AnalyzePhotoAsync(
            AssistantPhotoContent photo,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<AssistantMealSuggestions>> SuggestMealsAsync(
            IReadOnlyList<AssistantFoodItem> items,
            AssistantMealOptions? options = null,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();

        public Task<Result<string>> TranscribeAudioAsync(
            AssistantAudioContent audio,
            CancellationToken cancellation_token = default) =>
            throw new NotSupportedException();
    }
}
