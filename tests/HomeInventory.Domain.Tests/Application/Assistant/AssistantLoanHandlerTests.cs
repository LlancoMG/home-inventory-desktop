using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantLoanHandlerTests
{
    private static readonly DateTimeOffset test_now = new(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly today = new(2026, 12, 10);

    [Fact]
    public async Task StartAsync_FullPhrase_ShowsConfirmationWithoutLending()
    {
        var juan = new AssistantContact(Guid.NewGuid(), "Juan");
        var inventory = new StubInventory
        {
            Matches = [CreateMatch("Taladro", ("Garage › Estante", 1m))],
            Contacts = [juan]
        };
        var handler = CreateHandler(inventory);

        var result = await handler.StartAsync(100, "Prestale el taladro a Juan por una semana");

        var reply = Assert.Single(result.Value!);
        Assert.Contains("¿Prestar «Taladro»?", reply.Text);
        Assert.Contains("<b>Juan</b>", reply.Text);
        Assert.Contains("17/12/2026", reply.Text);
        Assert.Contains("Garage › Estante", reply.Text);
        Assert.Equal(
            [
                AssistantText.confirm_lend_label,
                AssistantText.cancel_label,
                AssistantText.change_contact_label,
                AssistantText.change_return_date_label
            ],
            reply.Buttons.Select(button => button.Label));
        Assert.Empty(inventory.Loans);
    }

    [Fact]
    public async Task Confirm_LendsOnceAndConsumesToken()
    {
        var juan = new AssistantContact(Guid.NewGuid(), "Juan");
        var match = CreateMatch("Taladro", ("Garage", 1m));
        var inventory = new StubInventory { Matches = [match], Contacts = [juan] };
        var handler = CreateHandler(inventory);
        var started = await handler.StartAsync(100, "prestá el taladro a juan hasta el 20/12");
        var confirm = ButtonData(started.Value![0], AssistantText.confirm_lend_label);

        var confirmed = await handler.HandleCallbackAsync(100, confirm);
        var repeated = await handler.HandleCallbackAsync(100, confirm);

        Assert.Contains("Presté «Taladro» a Juan", confirmed.Value![0].Text);
        Assert.Contains("20/12/2026", confirmed.Value![0].Text);
        var loan = Assert.Single(inventory.Loans);
        Assert.Equal(new AssistantNewLoan(match.Lots[0].LotId, juan.ContactId, 1m, new DateOnly(2026, 12, 20)), loan);
        Assert.Empty(inventory.CreatedContacts);
        Assert.True(repeated.IsFailure);
        Assert.False(handler.HasPendingOperation(100));
    }

    [Fact]
    public async Task UnknownContact_IsCreatedOnlyWhenConfirmed()
    {
        var inventory = new StubInventory { Matches = [CreateMatch("Taladro", ("Garage", 1m))] };
        var handler = CreateHandler(inventory);

        var started = await handler.StartAsync(100, "prestale el taladro a Marta por 2 semanas");

        Assert.Contains("Marta (contacto nuevo)", started.Value![0].Text);
        Assert.Empty(inventory.CreatedContacts);

        await handler.HandleCallbackAsync(100, ButtonData(started.Value![0], AssistantText.confirm_lend_label));

        Assert.Equal(["Marta"], inventory.CreatedContacts);
        Assert.Equal(today.AddDays(14), Assert.Single(inventory.Loans).ExpectedReturnDate);
    }

    [Fact]
    public async Task MissingData_AsksLotQuantityContactAndDateWithButtons()
    {
        var ana = new AssistantContact(Guid.NewGuid(), "Ana");
        var match = CreateMatch("Sillas", ("Living", 4m), ("Depósito", 2m));
        var inventory = new StubInventory { Matches = [match], Contacts = [ana] };
        var handler = CreateHandler(inventory);

        var lot_step = await handler.StartAsync(100, "/prestar sillas");
        Assert.Contains("¿De cuál lo prestás?", lot_step.Value![0].Text);
        Assert.Equal(3, lot_step.Value![0].Buttons.Count);

        var quantity_step = await handler.HandleCallbackAsync(100, lot_step.Value![0].Buttons[0].CallbackData);
        Assert.Contains("¿Cuánto de «Sillas» prestás?", quantity_step.Value![0].Text);
        Assert.Contains("Todo (4 unidades)", quantity_step.Value![0].Buttons.Select(button => button.Label));

        var invalid = await handler.HandlePendingTextAsync(100, "9");
        Assert.Contains("Escribí una cantidad entre 1 y 4 unidades", invalid.Value![0].Text);

        var contact_step = await handler.HandlePendingTextAsync(100, "2");
        Assert.Contains("¿A quién se lo prestás?", contact_step.Value![0].Text);
        Assert.Contains("👤 Ana", contact_step.Value![0].Buttons.Select(button => button.Label));

        var date_step = await handler.HandleCallbackAsync(100, contact_step.Value![0].Buttons[0].CallbackData);
        Assert.Contains("¿Para cuándo te lo devuelven?", date_step.Value![0].Text);
        Assert.Equal(
            ["📅 1 semana", "📅 2 semanas", "📅 1 mes", "📅 3 meses", AssistantText.cancel_label],
            date_step.Value![0].Buttons.Select(button => button.Label));

        var confirmation = await handler.HandleCallbackAsync(100, date_step.Value![0].Buttons[2].CallbackData);
        Assert.Contains("¿Prestar «Sillas»?", confirmation.Value![0].Text);

        await handler.HandleCallbackAsync(100, ButtonData(confirmation.Value![0], AssistantText.confirm_lend_label));

        var loan = Assert.Single(inventory.Loans);
        Assert.Equal(match.Lots[0].LotId, loan.LotId);
        Assert.Equal(2m, loan.Quantity);
        Assert.Equal(ana.ContactId, loan.ContactId);
        Assert.Equal(today.AddDays(30), loan.ExpectedReturnDate);
    }

    [Fact]
    public async Task TypedReturnDate_InThePast_IsRejected()
    {
        var inventory = new StubInventory
        {
            Matches = [CreateMatch("Taladro", ("Garage", 1m))],
            Contacts = [new AssistantContact(Guid.NewGuid(), "Juan")]
        };
        var handler = CreateHandler(inventory);
        await handler.StartAsync(100, "prestale el taladro a Juan");

        var past = await handler.HandlePendingTextAsync(100, "01/01/2026");
        var valid = await handler.HandlePendingTextAsync(100, "15/1");

        Assert.Contains("No entendí la fecha", past.Value![0].Text);
        Assert.Contains("15/01/2027", valid.Value![0].Text);
    }

    [Fact]
    public async Task SimilarContacts_OfferExistingAndNewOption()
    {
        var inventory = new StubInventory
        {
            Matches = [CreateMatch("Taladro", ("Garage", 1m))],
            Contacts =
            [
                new AssistantContact(Guid.NewGuid(), "Juan Pérez"),
                new AssistantContact(Guid.NewGuid(), "Juan Gómez")
            ]
        };
        var handler = CreateHandler(inventory);

        var started = await handler.StartAsync(100, "prestale el taladro a juan por un mes");

        var labels = started.Value![0].Buttons.Select(button => button.Label).ToArray();
        Assert.Contains("👤 Juan Pérez", labels);
        Assert.Contains("👤 Juan Gómez", labels);
        Assert.Contains("🆕 Nuevo: juan", labels);

        var confirmation = await handler.HandleCallbackAsync(100, started.Value![0].Buttons[1].CallbackData);
        Assert.Contains("<b>Juan Gómez</b>", confirmation.Value![0].Text);
    }

    [Fact]
    public async Task ChangeContactAndDate_FromConfirmation_AsksAgain()
    {
        var inventory = new StubInventory
        {
            Matches = [CreateMatch("Taladro", ("Garage", 1m))],
            Contacts = [new AssistantContact(Guid.NewGuid(), "Juan")]
        };
        var handler = CreateHandler(inventory);
        var started = await handler.StartAsync(100, "prestale el taladro a Juan por una semana");

        var contact_step = await handler.HandleCallbackAsync(
            100,
            ButtonData(started.Value![0], AssistantText.change_contact_label));
        var confirmation = await handler.HandlePendingTextAsync(100, "Lucía");
        var date_step = await handler.HandleCallbackAsync(
            100,
            ButtonData(confirmation.Value![0], AssistantText.change_return_date_label));

        Assert.Contains("¿A quién se lo prestás?", contact_step.Value![0].Text);
        Assert.Contains("Lucía (contacto nuevo)", confirmation.Value![0].Text);
        Assert.Contains("¿Para cuándo te lo devuelven?", date_step.Value![0].Text);
    }

    [Fact]
    public async Task ItemWithoutStock_IsNotOffered()
    {
        var inventory = new StubInventory { Matches = [CreateMatch("Taladro", ("Garage", 0m))] };
        var handler = CreateHandler(inventory);

        var result = await handler.StartAsync(100, "prestale el taladro a Juan");

        Assert.Contains("No hay stock de «taladro» para prestar", result.Value![0].Text);
        Assert.False(handler.HasPendingOperation(100));
    }

    [Fact]
    public async Task RequestedQuantityAboveStock_AsksQuantity()
    {
        var inventory = new StubInventory { Matches = [CreateMatch("Sillas", ("Living", 3m))] };
        var handler = CreateHandler(inventory);

        var result = await handler.StartAsync(100, "prestale 5 sillas a Juan");

        Assert.Contains("Pediste 5 unidades, pero hay 3 unidades", result.Value![0].Text);
    }

    [Fact]
    public async Task Cancel_RemovesPendingLoan()
    {
        var inventory = new StubInventory { Matches = [CreateMatch("Taladro", ("Garage", 1m))] };
        var handler = CreateHandler(inventory);
        var started = await handler.StartAsync(100, "prestale el taladro a Juan por una semana");

        var cancelled = await handler.HandleCallbackAsync(100, ButtonData(started.Value![0], AssistantText.cancel_label));

        Assert.Contains("No se prestó nada", cancelled.Value![0].Text);
        Assert.False(handler.HasPendingOperation(100));
        Assert.Empty(inventory.Loans);
    }

    [Fact]
    public async Task LendFailure_ReportsWarning()
    {
        var inventory = new StubInventory
        {
            Matches = [CreateMatch("Taladro", ("Garage", 1m))],
            LendError = new Error("Loan.InvalidQuantity", "La cantidad prestada debe ser mayor que cero.", ErrorType.Validation)
        };
        var handler = CreateHandler(inventory);
        var started = await handler.StartAsync(100, "prestale el taladro a Juan por una semana");

        var result = await handler.HandleCallbackAsync(100, ButtonData(started.Value![0], AssistantText.confirm_lend_label));

        Assert.Contains("No pude prestar «Taladro»", result.Value![0].Text);
    }

    [Theory]
    [InlineData("prestale el taladro a Juan", "taladro", "Juan", null)]
    [InlineData("Le presté 2 sillas a la vecina Marta", "sillas", "vecina Marta", 2)]
    [InlineData("le presté a Juan el taladro", "taladro", "Juan", null)]
    [InlineData("Por favor prestá dos platos al Tío Carlos", "platos", "Tío Carlos", 2)]
    [InlineData("prestar la olla", "olla", null, null)]
    public void Planner_ParsesItemContactAndQuantity(
        string text,
        string item,
        string? contact,
        int? quantity)
    {
        Assert.True(AssistantLoanPlanner.TryParse(text, today, out var request));
        Assert.Equal(item, request!.ItemQuery);
        Assert.Equal(contact, request.ContactName);
        Assert.Equal(quantity is null ? null : (decimal)quantity, request.Quantity);
    }

    [Theory]
    [InlineData("prestale el taladro a Juan por una semana", 7)]
    [InlineData("prestale el taladro a Juan por 10 días", 10)]
    [InlineData("prestale el taladro a Juan durante 2 meses", 62)]
    [InlineData("prestale el taladro a Juan hasta el 24/12", 14)]
    public void Planner_ParsesReturnDate(string text, int days)
    {
        Assert.True(AssistantLoanPlanner.TryParse(text, today, out var request));
        Assert.Equal("Juan", request!.ContactName);
        Assert.Equal(today.AddDays(days), request.ReturnDate);
    }

    [Theory]
    [InlineData("¿quién tiene el taladro?")]
    [InlineData("guardá el taladro")]
    [InlineData("/prestar taladro")]
    [InlineData("")]
    public void Planner_IgnoresOtherPhrases(string text)
    {
        Assert.False(AssistantLoanPlanner.IsLoanRequest(text));
    }

    [Fact]
    public void IntentParser_RecognizesLoanCommandAndPhrase()
    {
        Assert.Equal(AssistantIntent.LendItem, AssistantIntentParser.Parse("/prestar taladro").Intent);
        Assert.Equal(AssistantIntent.LendItem, AssistantIntentParser.Parse("/préstamo").Intent);
        Assert.Equal(AssistantIntent.LendItem, AssistantIntentParser.Parse("Prestale el taladro a Juan").Intent);
    }

    [Fact]
    public void HelpText_MentionsLoans()
    {
        Assert.Contains("🤝 <b>Préstamos</b>", AssistantQueryHandler.help_text);
        Assert.Contains("/prestamos", AssistantQueryHandler.help_text);
        Assert.Contains("/devolver", AssistantQueryHandler.help_text);
        Assert.Contains("/prestar", AssistantQueryHandler.help_text);
    }

    [Fact]
    public async Task Return_SingleMatch_ConfirmsAndReturnsToOrigin()
    {
        var loan = CreateLoan("Taladro", "Juan", "Casa › Garage");
        var inventory = new StubInventory { OpenLoans = [loan, CreateLoan("Escalera", "Ana", "Casa › Patio")] };
        var handler = CreateReturnHandler(inventory);

        var started = await handler.StartAsync(100, "Juan me devolvió el taladro");

        var reply = started.Value![0];
        Assert.Contains("¿Juan devolvió «Taladro»?", reply.Text);
        Assert.Contains("Casa › Garage", reply.Text);
        Assert.Equal(
            [AssistantText.confirm_return_label, AssistantText.cancel_label, AssistantText.other_place_label],
            reply.Buttons.Select(button => button.Label));
        Assert.Empty(inventory.Returned);

        var confirm = ButtonData(reply, AssistantText.confirm_return_label);
        var done = await handler.HandleCallbackAsync(100, confirm);
        var repeated = await handler.HandleCallbackAsync(100, confirm);

        Assert.Contains("Juan devolvió «Taladro»", done.Value![0].Text);
        Assert.Equal((loan.LoanId, loan.OriginSpaceId!.Value), Assert.Single(inventory.Returned));
        Assert.True(repeated.IsFailure);
    }

    [Fact]
    public async Task Return_OtherPlace_AsksDestinationAndUsesIt()
    {
        var loan = CreateLoan("Taladro", "Juan", "Casa › Garage");
        var shelf = new AssistantDestination(Guid.NewGuid(), "Estante 2", "Casa › Living › Estante 2");
        var inventory = new StubInventory { OpenLoans = [loan], Destinations = [shelf] };
        var handler = CreateReturnHandler(inventory);
        var started = await handler.StartAsync(100, "me devolvieron el taladro");

        var destinations = await handler.HandleCallbackAsync(100, ButtonData(started.Value![0], AssistantText.other_place_label));
        Assert.Contains("¿Dónde lo guardás?", destinations.Value![0].Text);

        var typed = await handler.HandlePendingTextAsync(100, "estante");
        Assert.Contains("Casa › Living › Estante 2", typed.Value![0].Text);

        await handler.HandleCallbackAsync(100, ButtonData(typed.Value![0], AssistantText.confirm_return_label));
        Assert.Equal((loan.LoanId, shelf.SpaceId), Assert.Single(inventory.Returned));
    }

    [Fact]
    public async Task Return_SeveralMatches_AsksWhichOne()
    {
        var inventory = new StubInventory
        {
            OpenLoans =
            [
                CreateLoan("Silla plegable", "Juan", "Living"),
                CreateLoan("Silla de playa", "Ana", "Garage")
            ]
        };
        var handler = CreateReturnHandler(inventory);

        var started = await handler.StartAsync(100, "/devolver sillas");

        Assert.Contains("¿Cuál te devolvieron?", started.Value![0].Text);
        Assert.Equal(3, started.Value![0].Buttons.Count);
        var picked = await handler.HandleCallbackAsync(100, started.Value![0].Buttons[1].CallbackData);
        Assert.Contains("¿Ana devolvió «Silla de playa»?", picked.Value![0].Text);
    }

    [Fact]
    public async Task Return_ByContactOnly_FindsTheirLoan()
    {
        var inventory = new StubInventory
        {
            OpenLoans = [CreateLoan("Taladro", "Juan", "Garage"), CreateLoan("Escalera", "Ana", "Patio")]
        };
        var handler = CreateReturnHandler(inventory);

        var started = await handler.StartAsync(100, "Ana me devolvió todo");

        Assert.Contains("¿Ana devolvió «Escalera»?", started.Value![0].Text);
    }

    [Fact]
    public async Task Return_WithoutLoans_SaysNothingPending()
    {
        var handler = CreateReturnHandler(new StubInventory());

        var started = await handler.StartAsync(100, "/devolver");

        Assert.Contains("No tenés nada prestado", started.Value![0].Text);
        Assert.False(handler.HasPendingOperation(100));
    }

    [Fact]
    public async Task List_ShowsLoansContactsDueDatesAndReturnButton()
    {
        var overdue = CreateLoan("Escalera", "Ana", "Patio") with { ExpectedReturnDate = today.AddDays(-2), IsOverdue = true };
        var inventory = new StubInventory { OpenLoans = [overdue, CreateLoan("Taladro", "Juan", "Garage")] };
        var handler = CreateReturnHandler(inventory);

        var listed = await handler.ListAsync("¿Qué tengo prestado?");

        var reply = listed.Value![0];
        Assert.Contains("Préstamos pendientes (2)", reply.Text);
        Assert.Contains("<b>Escalera</b> — 1 unidad · 👤 Ana", reply.Text);
        Assert.Contains("Vencido: tenía que volver el <b>08/12/2026</b>", reply.Text);
        Assert.Contains("1 préstamo vencido", reply.Text);
        Assert.Equal(AssistantLoanReturnHandler.start_return_callback, Assert.Single(reply.Buttons).CallbackData);

        var filtered = await handler.ListAsync("¿Qué le presté a Juan?");
        Assert.Contains("Préstamos a juan (1)", filtered.Value![0].Text);
        Assert.DoesNotContain("Escalera", filtered.Value![0].Text);

        var started = await handler.HandleCallbackAsync(100, AssistantLoanReturnHandler.start_return_callback);
        Assert.Contains("¿Cuál te devolvieron?", started.Value![0].Text);
    }

    [Fact]
    public async Task List_Empty_ExplainsHowToLend()
    {
        var listed = await CreateReturnHandler(new StubInventory()).ListAsync("/prestamos");

        Assert.Contains("No tenés nada prestado", listed.Value![0].Text);
        Assert.Empty(listed.Value![0].Buttons);
    }

    [Theory]
    [InlineData("Juan me devolvió el taladro", "taladro", "Juan")]
    [InlineData("me devolvió Juan el taladro", "taladro", "Juan")]
    [InlineData("me devolvieron la escalera", "escalera", null)]
    [InlineData("marcá como devuelto el taladro", "taladro", null)]
    public void Planner_ParsesReturn(string text, string item, string? contact)
    {
        Assert.True(AssistantLoanPlanner.TryParseReturn(text, out var request));
        Assert.Equal(item, request!.ItemQuery);
        Assert.Equal(contact, request.ContactName);
    }

    [Theory]
    [InlineData("¿Qué tengo prestado?", AssistantIntent.ListLoans)]
    [InlineData("mis préstamos", AssistantIntent.ListLoans)]
    [InlineData("¿qué le presté a Juan?", AssistantIntent.ListLoans)]
    [InlineData("/prestamos", AssistantIntent.ListLoans)]
    [InlineData("Juan me devolvió el taladro", AssistantIntent.ReturnLoan)]
    [InlineData("/devolver taladro", AssistantIntent.ReturnLoan)]
    [InlineData("¿cuándo me devuelve Juan el taladro?", AssistantIntent.ListLoans)]
    [InlineData("le presté a Juan el taladro", AssistantIntent.LendItem)]
    public void IntentParser_RecognizesReturnAndList(string text, AssistantIntent intent)
    {
        Assert.Equal(intent, AssistantIntentParser.Parse(text).Intent);
    }

    [Fact]
    public async Task Search_ShowsWhoHasTheItem()
    {
        var match = CreateMatch("Taladro", ("Garage", 0m)) with
        {
            LocationPath = "Todo prestado",
            OpenLoans = [CreateLoan("Taladro", "Juan", "Garage")]
        };
        var inventory = new StubInventory { Matches = [match] };
        var query = new AssistantQueryHandler(inventory, new UnusedModel(), new FixedClock());

        var reply = await query.AnswerAsync(100, "/buscar taladro");

        Assert.Contains("🤝 <b>Prestado</b>: 1 unidad a <b>Juan</b>", reply.Value!.Text);
        Assert.Contains("Vuelve el", reply.Value!.Text);
        Assert.Contains("Todo prestado", reply.Value!.Text);
    }

    private static AssistantLoanReturnHandler CreateReturnHandler(StubInventory inventory) =>
        new(inventory, new FixedClock());

    private static AssistantLoanInfo CreateLoan(string item, string contact, string origin) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            item,
            UnitOfMeasure.Unit,
            contact,
            1m,
            today.AddDays(7),
            false,
            Guid.NewGuid(),
            origin);

    private static AssistantLoanHandler CreateHandler(StubInventory inventory) =>
        new(inventory, new FixedClock());

    private static string ButtonData(AssistantReply reply, string label) =>
        reply.Buttons.Single(button => button.Label == label).CallbackData;

    private static AssistantItemMatch CreateMatch(
        string name,
        params (string Path, decimal Quantity)[] lots) =>
        new(
            Guid.NewGuid(),
            name,
            "Herramientas",
            lots[0].Path,
            lots.Sum(lot => lot.Quantity),
            UnitOfMeasure.Unit,
            0m,
            lots
                .Select(lot => new AssistantItemLot(Guid.NewGuid(), Guid.NewGuid(), lot.Path, lot.Quantity, null))
                .ToArray());

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => test_now;
    }

    private sealed class UnusedModel : IAssistantModel
    {
        public Task<Result<AssistantInterpretation>> InterpretAsync(
            string text,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantInterpretation>.Failure(AssistantModelErrors.Unavailable));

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

    private sealed class StubInventory : IAssistantInventory
    {
        public IReadOnlyList<AssistantItemMatch> Matches { get; init; } = [];

        public IReadOnlyList<AssistantContact> Contacts { get; init; } = [];

        public Error? LendError { get; init; }

        public List<string> CreatedContacts { get; } = [];

        public List<AssistantNewLoan> Loans { get; } = [];

        public IReadOnlyList<AssistantLoanInfo> OpenLoans { get; init; } = [];

        public IReadOnlyList<AssistantDestination> Destinations { get; init; } = [];

        public List<(Guid LoanId, Guid SpaceId)> Returned { get; } = [];

        public Task<Result<IReadOnlyList<AssistantItemMatch>>> SearchAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantItemMatch>>.Success(Matches));

        public Task<Result<IReadOnlyList<AssistantContact>>> ListContactsAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantContact>>.Success(Contacts));

        public Task<Result<AssistantContact>> CreateContactAsync(
            string name,
            CancellationToken cancellation_token = default)
        {
            CreatedContacts.Add(name);
            return Task.FromResult(Result<AssistantContact>.Success(new AssistantContact(Guid.NewGuid(), name)));
        }

        public Task<Result<Guid>> LendAsync(
            AssistantNewLoan loan,
            CancellationToken cancellation_token = default)
        {
            if (LendError is not null)
            {
                return Task.FromResult(Result<Guid>.Failure(LendError));
            }

            Loans.Add(loan);
            return Task.FromResult(Result<Guid>.Success(Guid.NewGuid()));
        }

        public Task<Result<IReadOnlyList<AssistantDestination>>> ListRecentDestinationsAsync(
            int limit,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success(Destinations.Take(limit).ToArray()));

        public Task<Result<IReadOnlyList<AssistantDestination>>> FindDestinationsAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success(
                Destinations.Where(destination => destination.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray()));

        public Task<Result<IReadOnlyList<AssistantCategoryOption>>> ListCategoriesAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantCategoryOption>>.Success([]));

        public Task<Result<Guid>> CreateItemAsync(
            AssistantNewItem item,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<Guid>.Success(Guid.NewGuid()));

        public Task<Result> AddStockAsync(
            AssistantStockAddition addition,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result<IReadOnlyList<AssistantFoodItem>>> ListFoodItemsAsync(
            int limit,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantFoodItem>>.Success([]));

        public Task<Result<AssistantExpiryReport>> ListExpiringAsync(
            int? days,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantExpiryReport>.Failure(AssistantErrors.NothingPending));

        public Task<Result> AttachItemPhotoAsync(
            Guid item_id,
            AssistantPhotoContent photo,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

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
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result<IReadOnlyList<AssistantLoanInfo>>> ListOpenLoansAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantLoanInfo>>.Success(OpenLoans));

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
            CancellationToken cancellation_token = default)
        {
            Returned.Add((loan_id, destination_space_id));
            return Task.FromResult(Result.Success());
        }

        public Task<Result> MoveItemAsync(
            Guid item_id,
            Guid destination_space_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());
    }
}
