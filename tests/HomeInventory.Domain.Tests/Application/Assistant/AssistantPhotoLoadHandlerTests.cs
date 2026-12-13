using System.Text;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantPhotoLoadHandlerTests
{
    private static readonly DateTimeOffset test_now = new(2026, 12, 6, 18, 0, 0, TimeSpan.Zero);

    private static AssistantPhoto CreatePhoto(string file_id = "file-1") =>
        new(file_id, "uniq-1", 1024, "image/jpeg", 800, 600);

    private static AssistantDestination CreateDestination(string name = "Alacena", string? path = null) =>
        new(Guid.NewGuid(), name, path ?? $"Casa › Cocina › {name}");

    [Fact]
    public async Task StartFromPhotoAsync_FullFlow_WipesBytesShowsPreviewCreatesItemsAndPreventsDoubleConfirm()
    {
        var raw_bytes = new byte[] { 10, 20, 30, 40 };
        var sanitized_bytes = new byte[] { 50, 60, 70 };
        var gateway = new StubTelegramGateway(raw_bytes);
        var sanitizer = new StubPhotoSanitizer(sanitized_bytes);
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem("Fideos", "Comida", "Matarazzo", 2m, "package", Confidence: 0.95m),
                    new AssistantDetectedItem("Aceite", "Comida", null, 1m, "liter", new DateOnly(2027, 5, 1), Confidence: 0.9m)
                ]))
        };
        var alacena = CreateDestination("Alacena");
        var heladera = CreateDestination("Heladera");
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [alacena, heladera]
        };
        var conversations = new AssistantConversationStore();
        var handler = new AssistantPhotoLoadHandler(
            gateway,
            sanitizer,
            model,
            inventory,
            new StubClock(test_now),
            conversations);

        var start_result = await handler.StartFromPhotoAsync(100, CreatePhoto());

        Assert.True(start_result.IsSuccess);
        // La foto original se limpia al terminar el análisis; la saneada queda en
        // memoria hasta confirmar para poder recortar cada artículo.
        Assert.All(raw_bytes, b => Assert.Equal(0, b));
        Assert.Equal(new byte[] { 50, 60, 70 }, sanitized_bytes);
        Assert.Empty(inventory.CreatedItems);
        Assert.Empty(inventory.StockAdditions);

        var destination_reply = Assert.Single(start_result.Value!);
        Assert.Contains("Fideos", destination_reply.Text);
        Assert.Contains("Aceite", destination_reply.Text);
        Assert.All(
            destination_reply.Buttons,
            button => Assert.True(Encoding.UTF8.GetByteCount(button.CallbackData) <= 64));

        var alacena_button = destination_reply.Buttons.First(button => button.Label == "📍 Alacena");
        var choose_result = await handler.HandleCallbackAsync(100, alacena_button.CallbackData);

        Assert.True(choose_result.IsSuccess);
        var preview = Assert.Single(choose_result.Value!);
        Assert.Contains("Destino: <b>Casa › Cocina › Alacena</b>", preview.Text);
        Assert.Contains("Vence 01/05/2027", preview.Text);
        Assert.Empty(inventory.CreatedItems);

        var save_button = preview.Buttons.First(button => button.Label == AssistantText.save_label);
        var confirm_result = await handler.HandleCallbackAsync(100, save_button.CallbackData);

        Assert.True(confirm_result.IsSuccess);
        Assert.Contains("Guardé 2 artículos", confirm_result.Value![0].Text);
        Assert.Equal(2, inventory.CreatedItems.Count);
        Assert.Equal(alacena.SpaceId, inventory.CreatedItems[0].DestinationSpaceId);
        // Sin recuadros y con dos artículos no se adjunta la foto entera, y al
        // terminar se borra de memoria.
        Assert.Empty(inventory.AttachedPhotos);
        Assert.All(sanitized_bytes, b => Assert.Equal(0, b));

        // El token es de un solo uso: pulsar el mismo botón no duplica el alta.
        var repeat_result = await handler.HandleCallbackAsync(100, save_button.CallbackData);
        Assert.True(repeat_result.IsFailure);
        Assert.Equal("Assistant.NothingPending", repeat_result.Error!.Code);
        Assert.Equal(2, inventory.CreatedItems.Count);
    }

    [Fact]
    public async Task Confirm_WithBoxes_CropsEachItemAndAttachesPhoto()
    {
        var sanitized_bytes = new byte[] { 50, 60, 70 };
        var sanitizer = new StubPhotoSanitizer(sanitized_bytes);
        var fideos_box = new AssistantBoundingBox(100, 50, 500, 400);
        var aceite_box = new AssistantBoundingBox(200, 500, 900, 950);
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem("Fideos", "Comida", null, 1m, "package", Confidence: 0.95m, Box: fideos_box),
                    new AssistantDetectedItem("Aceite", "Comida", null, 1m, "liter", Confidence: 0.9m, Box: aceite_box)
                ]))
        };
        var inventory = new StubAssistantInventory { RecentDestinations = [CreateDestination("Alacena")] };
        var handler = new AssistantPhotoLoadHandler(
            new StubTelegramGateway([1, 2, 3]),
            sanitizer,
            model,
            inventory,
            new StubClock(test_now));

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        var preview = await handler.HandleCallbackAsync(
            100,
            start.Value![0].Buttons.First(button => button.Label == "📍 Alacena").CallbackData);
        var saved = await handler.HandleCallbackAsync(
            100,
            preview.Value![0].Buttons.First(button => button.Label == AssistantText.save_label).CallbackData);

        Assert.True(saved.IsSuccess);
        Assert.Equal([fideos_box, aceite_box], sanitizer.CropRequests);
        Assert.Equal(2, inventory.AttachedPhotos.Count);
        Assert.All(inventory.AttachedPhotos, photo => Assert.Equal(new byte[] { 7, 7, 7 }, photo.Bytes));
        Assert.Contains("Fideos</b> — 1 paquete · 🆕 nuevo · 📸 foto recortada", saved.Value![0].Text);
        Assert.All(sanitized_bytes, b => Assert.Equal(0, b));
    }

    [Fact]
    public async Task Confirm_SingleItemWithoutBox_AttachesWholePhoto()
    {
        var sanitizer = new StubPhotoSanitizer([50, 60, 70]);
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem("Taladro", "Herramientas", null, 1m, "unit", Confidence: 0.95m)
                ]))
        };
        var inventory = new StubAssistantInventory { RecentDestinations = [CreateDestination("Alacena")] };
        var handler = new AssistantPhotoLoadHandler(
            new StubTelegramGateway([1, 2, 3]),
            sanitizer,
            model,
            inventory,
            new StubClock(test_now));

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        var preview = await handler.HandleCallbackAsync(100, start.Value![0].Buttons[0].CallbackData);
        var saved = await handler.HandleCallbackAsync(
            100,
            preview.Value![0].Buttons.First(button => button.Label == AssistantText.save_label).CallbackData);

        Assert.Empty(sanitizer.CropRequests);
        var attached = Assert.Single(inventory.AttachedPhotos);
        Assert.Equal(new byte[] { 50, 60, 70 }, attached.Bytes);
        Assert.Contains(AssistantPhotoLoadHandler.whole_photo_note, saved.Value![0].Text);
    }

    [Fact]
    public async Task Rename_FromPreview_ChangesChosenItemBeforeSaving()
    {
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem("Fideos", "Comida", null, 1m, "package", Confidence: 0.95m),
                    new AssistantDetectedItem("Aceite", "Comida", null, 1m, "liter", Confidence: 0.9m)
                ]))
        };
        var inventory = new StubAssistantInventory { RecentDestinations = [CreateDestination("Alacena")] };
        var handler = new AssistantPhotoLoadHandler(
            new StubTelegramGateway([1, 2, 3]),
            new StubPhotoSanitizer([50, 60, 70]),
            model,
            inventory,
            new StubClock(test_now));

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        var preview = await handler.HandleCallbackAsync(
            100,
            start.Value![0].Buttons.First(button => button.Label == "📍 Alacena").CallbackData);
        var rename_button = preview.Value![0].Buttons.First(button => button.Label == AssistantText.rename_label);

        var choose = await handler.HandleCallbackAsync(100, rename_button.CallbackData);
        Assert.Contains("¿A qué artículo le cambio el nombre?", choose.Value![0].Text);
        Assert.Equal(["✏️ Fideos", "✏️ Aceite", AssistantText.back_label], choose.Value[0].Buttons.Select(button => button.Label));

        var prompt = await handler.HandleCallbackAsync(100, choose.Value[0].Buttons[1].CallbackData);
        Assert.Contains("Ahora se llama <b>Aceite</b>", prompt.Value![0].Text);

        var empty = await handler.HandlePendingTextAsync(100, "   ");
        Assert.Contains("no puede quedar vacío", empty.Value![0].Text);

        var renamed = await handler.HandlePendingTextAsync(100, "  Aceite   de oliva ");
        Assert.True(renamed.IsSuccess);
        Assert.Contains("Cambié «Aceite» por «Aceite de oliva»", renamed.Value![0].Text);
        var new_preview = renamed.Value[1];
        Assert.Contains("<b>Aceite de oliva</b>", new_preview.Text);

        await handler.HandleCallbackAsync(
            100,
            new_preview.Buttons.First(button => button.Label == AssistantText.save_label).CallbackData);
        Assert.Equal(["Fideos", "Aceite de oliva"], inventory.CreatedItems.Select(item => item.Name));
    }

    [Fact]
    public async Task Rename_SingleItem_AsksNameDirectlyAndBackKeepsName()
    {
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem("Taladro", "Herramientas", null, 1m, "unit", Confidence: 0.95m)
                ]))
        };
        var inventory = new StubAssistantInventory { RecentDestinations = [CreateDestination("Alacena")] };
        var handler = new AssistantPhotoLoadHandler(
            new StubTelegramGateway([1, 2, 3]),
            new StubPhotoSanitizer([50, 60, 70]),
            model,
            inventory,
            new StubClock(test_now));

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        var preview = await handler.HandleCallbackAsync(100, start.Value![0].Buttons[0].CallbackData);
        var prompt = await handler.HandleCallbackAsync(
            100,
            preview.Value![0].Buttons.First(button => button.Label == AssistantText.rename_label).CallbackData);
        Assert.Contains("Ahora se llama <b>Taladro</b>", prompt.Value![0].Text);

        var back = await handler.HandleCallbackAsync(100, prompt.Value[0].Buttons.Single().CallbackData);
        Assert.Contains("Revisá antes de guardar", back.Value![0].Text);

        // Después de volver, un texto ya no renombra: se pide usar los botones.
        var text = await handler.HandlePendingTextAsync(100, "Otro nombre");
        Assert.Contains("Tenés una carga en curso", text.Value![0].Text);
    }

    [Fact]
    public async Task StartFromPhotoAsync_DuplicateByBarcode_OffersAddOrNewAndAddsStockWhenChosen()
    {
        var existing_id = Guid.NewGuid();
        var existing = new AssistantItemMatch(
            existing_id,
            "Leche entera",
            "Comida",
            "Casa › Cocina › Heladera",
            1m,
            UnitOfMeasure.Liter,
            2m,
            [])
        {
            Barcode = "7790895001234"
        };
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [CreateDestination("Heladera")],
            SearchHandler = query => query == "7790895001234" ? [existing] : []
        };
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem(
                        "Leche",
                        "Comida",
                        null,
                        2m,
                        "liter",
                        Barcode: "7790895001234",
                        Confidence: 0.9m)
                ]))
        };
        var handler = CreateHandler(inventory, model);

        var start_result = await handler.StartFromPhotoAsync(100, CreatePhoto());

        Assert.True(start_result.IsSuccess);
        var dup_reply = Assert.Single(start_result.Value!);
        Assert.Contains("Ya tenés algo parecido", dup_reply.Text);
        Assert.Contains("Coincide por código de barras", dup_reply.Text);
        var add_button = dup_reply.Buttons.First(button => button.Label == AssistantText.add_to_existing_label);

        var after_dup = await handler.HandleCallbackAsync(100, add_button.CallbackData);
        Assert.True(after_dup.IsSuccess);
        var pick_dest = after_dup.Value![0].Buttons.First(button => button.Label == "📍 Heladera");

        var preview = await handler.HandleCallbackAsync(100, pick_dest.CallbackData);
        Assert.True(preview.IsSuccess);
        Assert.Contains("se suma al existente", preview.Value![0].Text);
        var save_button = preview.Value[0].Buttons.First(button => button.Label == AssistantText.save_label);

        var confirm = await handler.HandleCallbackAsync(100, save_button.CallbackData);
        Assert.True(confirm.IsSuccess);
        Assert.Empty(inventory.CreatedItems);
        var addition = Assert.Single(inventory.StockAdditions);
        Assert.Equal(existing_id, addition.ItemId);
        Assert.Equal(2m, addition.Quantity);
    }

    [Fact]
    public async Task StartFromPhotoAsync_DuplicateByExactName_OffersCreateNewAndCreatesItem()
    {
        var existing = new AssistantItemMatch(
            Guid.NewGuid(),
            "Café molido",
            "Comida",
            "Casa › Cocina › Alacena",
            1m,
            UnitOfMeasure.Package,
            0m,
            []);
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [CreateDestination("Alacena")],
            SearchHandler = query => query == "Cafe molido" ? [existing] : []
        };
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem("Cafe molido", "Comida", null, 1m, "package", Confidence: 0.9m)
                ]))
        };
        var handler = CreateHandler(inventory, model);

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        Assert.Contains("nombre exacto", start.Value![0].Text);

        var new_button = start.Value[0].Buttons.First(button => button.Label == AssistantText.create_new_label);
        var dest_step = await handler.HandleCallbackAsync(100, new_button.CallbackData);
        var dest_button = dest_step.Value![0].Buttons.First(button => button.Label == "📍 Alacena");
        var preview = await handler.HandleCallbackAsync(100, dest_button.CallbackData);
        var save_button = preview.Value![0].Buttons.First(button => button.Label == AssistantText.save_label);

        var confirm = await handler.HandleCallbackAsync(100, save_button.CallbackData);

        Assert.True(confirm.IsSuccess);
        Assert.Single(inventory.CreatedItems);
        Assert.Empty(inventory.StockAdditions);
    }

    [Fact]
    public async Task HandlePendingTextAsync_AmbiguousAndMissingDestinations_HandlesBothWithoutCreatingSpaces()
    {
        var estante_cocina = CreateDestination("Estante 1", "Casa › Cocina › Estante 1");
        var estante_garaje = CreateDestination("Estante 1", "Casa › Garaje › Estante 1");
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [estante_cocina],
            FindDestinationsHandler = query => query switch
            {
                "Estante" => [estante_cocina, estante_garaje],
                "Sótano" => [],
                _ => []
            }
        };
        var handler = CreateHandler(inventory, CreateSingleItemModel("Tornillos"));

        await handler.StartFromPhotoAsync(100, CreatePhoto());

        var missing = await handler.HandlePendingTextAsync(100, "Sótano");
        Assert.True(missing.IsSuccess);
        Assert.Contains("Los espacios nuevos se crean desde la app de escritorio", missing.Value![0].Text);

        var ambiguous = await handler.HandlePendingTextAsync(100, "Estante");
        Assert.True(ambiguous.IsSuccess);
        Assert.Contains("Casa › Cocina › Estante 1", ambiguous.Value![0].Text);
        Assert.Contains("Casa › Garaje › Estante 1", ambiguous.Value[0].Text);

        var pick_second = ambiguous.Value[0].Buttons[1];
        var preview = await handler.HandleCallbackAsync(100, pick_second.CallbackData);
        Assert.True(preview.IsSuccess);
        Assert.Contains("Casa › Garaje › Estante 1", preview.Value![0].Text);
    }

    [Fact]
    public async Task Cancel_FromConfirmation_ClearsPendingWithoutWriting()
    {
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [CreateDestination("Alacena")]
        };
        var handler = CreateHandler(inventory, CreateSingleItemModel("Arroz"));

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        var dest_button = start.Value![0].Buttons[0];
        var preview = await handler.HandleCallbackAsync(100, dest_button.CallbackData);
        var cancel_button = preview.Value![0].Buttons.First(button => button.Label == AssistantText.cancel_label);

        var cancel_result = await handler.HandleCallbackAsync(100, cancel_button.CallbackData);

        Assert.True(cancel_result.IsSuccess);
        Assert.Contains("Operación cancelada", cancel_result.Value![0].Text);
        Assert.False(handler.HasPendingOperation(100));
        Assert.Empty(inventory.CreatedItems);
        Assert.Empty(inventory.StockAdditions);
    }

    [Fact]
    public async Task Confirm_PartialFailure_ReportsSavedAndRetriesOnlyFailedItems()
    {
        var fail_first_attempt = true;
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [CreateDestination("Alacena")],
            CreateItemHandler = item =>
            {
                if (item.Name == "Fideos" && fail_first_attempt)
                {
                    fail_first_attempt = false;
                    return Result<Guid>.Failure(new Error("Item.Error", "Fallo transitorio.", ErrorType.Unavailable));
                }

                return Result<Guid>.Success(Guid.NewGuid());
            }
        };
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem("Arroz", "Comida", null, 1m, "kilogram", Confidence: 0.9m),
                    new AssistantDetectedItem("Fideos", "Comida", null, 2m, "package", Confidence: 0.9m)
                ]))
        };
        var handler = CreateHandler(inventory, model);

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        var dest = await handler.HandleCallbackAsync(100, start.Value![0].Buttons[0].CallbackData);
        var save = dest.Value![0].Buttons.First(button => button.Label == AssistantText.save_label);

        var first_confirm = await handler.HandleCallbackAsync(100, save.CallbackData);
        Assert.True(first_confirm.IsSuccess);
        Assert.Contains("Guardé 1 artículo", first_confirm.Value![0].Text);
        Assert.Contains("No pude guardar 1 artículo", first_confirm.Value[0].Text);
        Assert.Single(inventory.CreatedItems);

        var retry_button = first_confirm.Value[0].Buttons.First(button => button.Label == AssistantText.retry_label);
        Assert.NotEqual(save.CallbackData, retry_button.CallbackData);

        var retry_confirm = await handler.HandleCallbackAsync(100, retry_button.CallbackData);
        Assert.True(retry_confirm.IsSuccess);
        Assert.Contains("Guardé 1 artículo", retry_confirm.Value![0].Text);
        Assert.Equal(2, inventory.CreatedItems.Count);
        Assert.False(handler.HasPendingOperation(100));
    }

    [Fact]
    public async Task StartFromPhotoAsync_ModelBlocked_WipesBytesAndReturnsErrorWithoutWriting()
    {
        var raw_bytes = new byte[] { 1, 2, 3 };
        var sanitized_bytes = new byte[] { 4, 5, 6 };
        var gateway = new StubTelegramGateway(raw_bytes);
        var sanitizer = new StubPhotoSanitizer(sanitized_bytes);
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Failure(AssistantModelErrors.Blocked)
        };
        var inventory = new StubAssistantInventory();
        var handler = new AssistantPhotoLoadHandler(
            gateway,
            sanitizer,
            model,
            inventory,
            new StubClock(test_now));

        var result = await handler.StartFromPhotoAsync(100, CreatePhoto());

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.Blocked", result.Error!.Code);
        Assert.All(raw_bytes, b => Assert.Equal(0, b));
        Assert.All(sanitized_bytes, b => Assert.Equal(0, b));
        Assert.False(handler.HasPendingOperation(100));
    }

    [Fact]
    public async Task Preview_VeryLongItemsList_SplitsAcrossMessagesWithButtonsLast()
    {
        var long_items = Enumerable.Range(1, 10)
            .Select(index => new AssistantDetectedItem(
                $"Artículo {index} " + new string('x', 180),
                "Comida",
                new string('m', 90),
                1m,
                "unit",
                new DateOnly(2027, 1, 1),
                $"77900000000{index:00}",
                new Dictionary<string, string> { ["brand"] = new string('b', 160) },
                0.95m))
            .ToArray();
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [CreateDestination("Alacena")]
        };
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis(long_items))
        };
        var handler = CreateHandler(inventory, model);

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        var dest_button = start.Value![0].Buttons[0];
        var preview = await handler.HandleCallbackAsync(100, dest_button.CallbackData);

        Assert.True(preview.IsSuccess);
        Assert.True(preview.Value!.Count > 1);
        Assert.All(preview.Value, reply => Assert.True(reply.Text.Length <= 4096));
        for (var index = 0; index < preview.Value.Count - 1; index++)
        {
            Assert.Empty(preview.Value[index].Buttons);
        }

        Assert.NotEmpty(preview.Value[^1].Buttons);
    }

    [Fact]
    public async Task ChangeDestinationAndOtherButton_AllowsSwitchingSpaceBeforeConfirm()
    {
        var alacena = CreateDestination("Alacena");
        var despensa = CreateDestination("Despensa");
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [alacena],
            FindDestinationsHandler = query => query == "Despensa" ? [despensa] : []
        };
        var handler = CreateHandler(inventory, CreateSingleItemModel("Harina"));

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        var first_pick = await handler.HandleCallbackAsync(100, start.Value![0].Buttons[0].CallbackData);
        var change_button = first_pick.Value![0].Buttons.First(b => b.Label == AssistantText.change_destination_label);

        var reopened = await handler.HandleCallbackAsync(100, change_button.CallbackData);
        var other_button = reopened.Value![0].Buttons.First(b => b.Label == AssistantText.search_destination_label);
        var prompt = await handler.HandleCallbackAsync(100, other_button.CallbackData);
        Assert.Contains("¿En qué espacio lo guardo?", prompt.Value![0].Text);

        var new_preview = await handler.HandlePendingTextAsync(100, "Despensa");
        Assert.Contains("Casa › Cocina › Despensa", new_preview.Value![0].Text);

        var save_button = new_preview.Value[0].Buttons.First(b => b.Label == AssistantText.save_label);
        await handler.HandleCallbackAsync(100, save_button.CallbackData);

        var created = Assert.Single(inventory.CreatedItems);
        Assert.Equal(despensa.SpaceId, created.DestinationSpaceId);
    }

    [Fact]
    public async Task StartFromPhotoAsync_SecondPhotoWhilePending_ReturnsOperationInProgress()
    {
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [CreateDestination("Alacena")]
        };
        var handler = CreateHandler(inventory, CreateSingleItemModel("Azúcar"));

        var first = await handler.StartFromPhotoAsync(100, CreatePhoto("p1"));
        Assert.True(first.IsSuccess);

        var second = await handler.StartFromPhotoAsync(100, CreatePhoto("p2"));
        Assert.True(second.IsFailure);
        Assert.Equal("Assistant.OperationInProgress", second.Error!.Code);
    }

    [Fact]
    public async Task StartFromPhotoAsync_OversizedOrNonImagePhoto_FailsBeforeDownload()
    {
        var handler = CreateHandler(new StubAssistantInventory(), CreateSingleItemModel("Sal"));

        var too_large = await handler.StartFromPhotoAsync(
            100,
            new AssistantPhoto("f1", "u1", AssistantPhotoLoadHandler.maximum_photo_bytes + 1, "image/jpeg", 100, 100));
        var wrong_mime = await handler.StartFromPhotoAsync(
            100,
            new AssistantPhoto("f2", "u2", 1000, "application/pdf", 0, 0));

        Assert.True(too_large.IsFailure);
        Assert.Equal("AssistantModel.PhotoTooLarge", too_large.Error!.Code);
        Assert.True(wrong_mime.IsFailure);
        Assert.Equal("AssistantModel.PhotoUnsupported", wrong_mime.Error!.Code);
    }

    [Fact]
    public async Task DuplicateSkip_SkipsSingleItemOrCancelsWhenAllSkipped()
    {
        var existing = new AssistantItemMatch(
            Guid.NewGuid(),
            "Sal",
            "Comida",
            "Casa › Cocina › Alacena",
            1m,
            UnitOfMeasure.Package,
            0m,
            []);
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [CreateDestination("Alacena")],
            SearchHandler = query => query == "Sal" ? [existing] : []
        };
        var model = new StubAssistantModel
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem("Sal", "Comida", null, 1m, "package", Confidence: 0.9m)
                ]))
        };
        var handler = CreateHandler(inventory, model);

        var start = await handler.StartFromPhotoAsync(100, CreatePhoto());
        var skip_button = start.Value![0].Buttons.First(b => b.Label == AssistantText.skip_item_label);

        var after_skip = await handler.HandleCallbackAsync(100, skip_button.CallbackData);

        Assert.True(after_skip.IsSuccess);
        Assert.Contains("Omitiste todos los artículos", after_skip.Value![0].Text);
        Assert.False(handler.HasPendingOperation(100));
    }

    [Theory]
    [InlineData("Guardá leche, 2 arroces y fideos en la alacena", 3, "alacena")]
    [InlineData("agregá yerba y azúcar", 2, null)]
    [InlineData("guardá 2 leches en la heladera", 1, "heladera")]
    public void Planner_ParseItems_SplitsListAndKeepsDestination(string text, int count, string? destination)
    {
        var requests = AssistantTextLoadPlanner.ParseItems(text);

        Assert.Equal(count, requests.Count);
        Assert.All(requests, request => Assert.Equal(destination, request.DestinationQuery));
        if (count == 3)
        {
            Assert.Equal(["leche", "arroz", "fideos"], requests.Select(request => request.Name));
            Assert.Equal(2m, requests[1].Quantity);
        }
    }

    [Fact]
    public void Planner_ParseCommandItems_SplitsCommandArgument()
    {
        var requests = AssistantTextLoadPlanner.ParseCommandItems("leche, arroz");

        Assert.Equal(["leche", "arroz"], requests.Select(request => request.Name));
    }

    [Fact]
    public async Task StartFromTextItemsAsync_AllTogether_SavesEveryItemInChosenPlace()
    {
        var alacena = CreateDestination("Alacena");
        var inventory = new StubAssistantInventory { RecentDestinations = [alacena] };
        var handler = CreateHandler(inventory, new StubAssistantModel());

        var started = await handler.StartFromTextItemsAsync(100, AssistantTextLoadPlanner.ParseItems("guardá leche, arroz y fideos"));

        Assert.True(started.IsSuccess);
        var prompt = started.Value![^1];
        Assert.Contains("Anoté 3 artículos", prompt.Text);
        Assert.Contains("¿Dónde guardo todo junto?", prompt.Text);
        Assert.Contains(prompt.Buttons, button => button.Label == AssistantText.each_place_label);

        var preview = await handler.HandleCallbackAsync(100, prompt.Buttons.First(button => button.Label.Contains("Alacena")).CallbackData);
        Assert.Contains("Destino: ", preview.Value![0].Text);
        var saved = await handler.HandleCallbackAsync(100, preview.Value[0].Buttons.Single(button => button.Label == AssistantText.save_label).CallbackData);

        Assert.True(saved.IsSuccess);
        Assert.Equal(3, inventory.CreatedItems.Count);
        Assert.All(inventory.CreatedItems, item => Assert.Equal(alacena.SpaceId, item.DestinationSpaceId));
    }

    [Fact]
    public async Task StartFromTextItemsAsync_EachPlace_AsksPerItemAndSavesInEachPlace()
    {
        var alacena = CreateDestination("Alacena");
        var heladera = CreateDestination("Heladera");
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [alacena, heladera],
            FindDestinationsHandler = query => query == "heladera" ? [heladera] : []
        };
        var handler = CreateHandler(inventory, new StubAssistantModel());

        var started = await handler.StartFromTextItemsAsync(100, AssistantTextLoadPlanner.ParseItems("guardá leche y arroz"));
        var each = await handler.HandleCallbackAsync(
            100,
            started.Value![^1].Buttons.Single(button => button.Label == AssistantText.each_place_label).CallbackData);

        Assert.Contains("Lugar de cada artículo (1 de 2)", each.Value![0].Text);
        Assert.Contains("<b>leche</b>", each.Value[0].Text);

        // El primero se escribe; el segundo se elige con un botón.
        var second = await handler.HandlePendingTextAsync(100, "heladera");
        Assert.Contains("Lugar de cada artículo (2 de 2)", second.Value![0].Text);
        var preview = await handler.HandleCallbackAsync(
            100,
            second.Value[0].Buttons.First(button => button.Label.Contains("Alacena")).CallbackData);

        Assert.Contains("Cada uno en su lugar", preview.Value![0].Text);
        await handler.HandleCallbackAsync(100, preview.Value[0].Buttons.Single(button => button.Label == AssistantText.save_label).CallbackData);

        Assert.Equal(heladera.SpaceId, inventory.CreatedItems.Single(item => item.Name == "leche").DestinationSpaceId);
        Assert.Equal(alacena.SpaceId, inventory.CreatedItems.Single(item => item.Name == "arroz").DestinationSpaceId);
    }

    [Fact]
    public async Task StartFromTextItemsAsync_DuplicateAddedToExisting_GoesWithExistingByDefault()
    {
        var alacena = CreateDestination("Alacena");
        var despensa_id = Guid.NewGuid();
        var existing = new AssistantItemMatch(
            Guid.NewGuid(),
            "Leche",
            "Comida",
            "Casa › Cocina › Heladera",
            2m,
            UnitOfMeasure.Unit,
            0m,
            [new AssistantItemLot(Guid.NewGuid(), despensa_id, "Casa › Cocina › Heladera", 2m, null)]);
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [alacena],
            SearchHandler = query => query.Equals("leche", StringComparison.OrdinalIgnoreCase) ? [existing] : []
        };
        var handler = CreateHandler(inventory, new StubAssistantModel());

        var started = await handler.StartFromTextItemsAsync(100, AssistantTextLoadPlanner.ParseItems("guardá leche y arroz"));
        Assert.Contains("Lo que anotaste", started.Value![0].Text);
        var after_duplicate = await handler.HandleCallbackAsync(
            100,
            started.Value[0].Buttons.Single(button => button.Label == AssistantText.add_to_existing_label).CallbackData);
        Assert.Contains("queda junto a él", after_duplicate.Value![^1].Text);

        var preview = await handler.HandleCallbackAsync(
            100,
            after_duplicate.Value[^1].Buttons.First(button => button.Label.Contains("Alacena")).CallbackData);
        Assert.Contains("Cada uno en su lugar", preview.Value![0].Text);
        await handler.HandleCallbackAsync(100, preview.Value[0].Buttons.Single(button => button.Label == AssistantText.save_label).CallbackData);

        Assert.Equal(despensa_id, Assert.Single(inventory.StockAdditions).SpaceId);
        Assert.Equal(alacena.SpaceId, Assert.Single(inventory.CreatedItems).DestinationSpaceId);
    }

    [Fact]
    public async Task StartFromTextItemsAsync_OnlyAdditions_SkipsDestinationQuestion()
    {
        var space_id = Guid.NewGuid();
        AssistantItemMatch Existing(string name) => new(
            Guid.NewGuid(),
            name,
            "Comida",
            "Casa › Alacena",
            1m,
            UnitOfMeasure.Unit,
            0m,
            [new AssistantItemLot(Guid.NewGuid(), space_id, "Casa › Alacena", 1m, null)]);
        var inventory = new StubAssistantInventory { SearchHandler = query => [Existing(query)] };
        var handler = CreateHandler(inventory, new StubAssistantModel());

        var started = await handler.StartFromTextItemsAsync(100, AssistantTextLoadPlanner.ParseItems("guardá yerba y azúcar"));
        var second = await handler.HandleCallbackAsync(
            100,
            started.Value![0].Buttons.Single(button => button.Label == AssistantText.add_to_existing_label).CallbackData);
        var preview = await handler.HandleCallbackAsync(
            100,
            second.Value![0].Buttons.Single(button => button.Label == AssistantText.add_to_existing_label).CallbackData);

        Assert.Contains("Revisá antes de guardar", preview.Value![0].Text);
        Assert.Contains("Casa › Alacena", preview.Value[0].Text);
    }

    [Fact]
    public async Task EachPlace_WithExistingButton_UsesExistingLocationForThatItem()
    {
        var alacena = CreateDestination("Alacena");
        var heladera_id = Guid.NewGuid();
        var existing = new AssistantItemMatch(
            Guid.NewGuid(),
            "Leche",
            "Comida",
            "Casa › Heladera",
            2m,
            UnitOfMeasure.Unit,
            0m,
            [new AssistantItemLot(Guid.NewGuid(), heladera_id, "Casa › Heladera", 2m, null)]);
        var inventory = new StubAssistantInventory
        {
            RecentDestinations = [alacena],
            SearchHandler = query => query.Equals("leche", StringComparison.OrdinalIgnoreCase) ? [existing] : []
        };
        var handler = CreateHandler(inventory, new StubAssistantModel());

        var started = await handler.StartFromTextItemsAsync(100, AssistantTextLoadPlanner.ParseItems("guardá leche y arroz"));
        var prompt = await handler.HandleCallbackAsync(
            100,
            started.Value![0].Buttons.Single(button => button.Label == AssistantText.add_to_existing_label).CallbackData);
        var each = await handler.HandleCallbackAsync(
            100,
            prompt.Value![^1].Buttons.Single(button => button.Label == AssistantText.each_place_label).CallbackData);
        var with_existing = each.Value![0].Buttons.Single(button => button.Label.StartsWith(AssistantText.with_existing_label, StringComparison.Ordinal));
        var second = await handler.HandleCallbackAsync(100, with_existing.CallbackData);

        Assert.Contains("(2 de 2)", second.Value![0].Text);
        Assert.Contains("Heladera", second.Value[0].Text);
        var cancelled = await handler.HandleCallbackAsync(
            100,
            second.Value[0].Buttons.Single(button => button.Label == AssistantText.cancel_label).CallbackData);
        Assert.True(cancelled.IsSuccess);
        Assert.Empty(inventory.StockAdditions);
    }

    private static AssistantPhotoLoadHandler CreateHandler(
        StubAssistantInventory inventory,
        StubAssistantModel model) =>
        new(
            new StubTelegramGateway([1, 2, 3]),
            new StubPhotoSanitizer([4, 5, 6]),
            model,
            inventory,
            new StubClock(test_now));

    private static StubAssistantModel CreateSingleItemModel(string name) =>
        new()
        {
            PhotoAnalysisResult = Result<AssistantPhotoAnalysis>.Success(
                new AssistantPhotoAnalysis([
                    new AssistantDetectedItem(name, "Comida", null, 1m, "unit", Confidence: 0.9m)
                ]))
        };

    private sealed class StubClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private sealed class StubTelegramGateway(byte[] photo_bytes) : ITelegramGateway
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
                new AssistantPhotoContent(photo_bytes, "image/jpeg")));

        public Task<Result<AssistantAudioContent>> DownloadVoiceAsync(
            string file_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantAudioContent>.Success(
                new AssistantAudioContent([1, 2, 3], "audio/ogg")));
    }

    private sealed class StubPhotoSanitizer(byte[] sanitized_bytes) : IAssistantPhotoSanitizer
    {
        public Result<AssistantPhotoContent> Sanitize(AssistantPhotoContent raw_photo) =>
            Result<AssistantPhotoContent>.Success(
                new AssistantPhotoContent(sanitized_bytes, "image/jpeg"));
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
        public Result<AssistantPhotoAnalysis> PhotoAnalysisResult { get; set; } =
            Result<AssistantPhotoAnalysis>.Success(new AssistantPhotoAnalysis([]));

        public Task<Result<AssistantInterpretation>> InterpretAsync(
            string text,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantInterpretation>.Success(
                new AssistantInterpretation(AssistantIntent.Unknown, text)));

        public Task<Result<AssistantPhotoAnalysis>> AnalyzePhotoAsync(
            AssistantPhotoContent photo,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(PhotoAnalysisResult);

        public Task<Result<AssistantMealSuggestions>> SuggestMealsAsync(
            IReadOnlyList<AssistantFoodItem> items,
            AssistantMealOptions? options = null,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantMealSuggestions>.Success(
                new AssistantMealSuggestions([])));

        public Task<Result<string>> TranscribeAudioAsync(
            AssistantAudioContent audio,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<string>.Success("guardá leche en la heladera"));
    }

    private sealed class StubAssistantInventory : IAssistantInventory
    {
        public List<AssistantNewItem> CreatedItems { get; } = [];

        public List<AssistantStockAddition> StockAdditions { get; } = [];

        public IReadOnlyList<AssistantDestination> RecentDestinations { get; set; } = [];

        public Func<string, IReadOnlyList<AssistantItemMatch>> SearchHandler { get; set; } = _ => [];

        public Func<string, IReadOnlyList<AssistantDestination>> FindDestinationsHandler { get; set; } = _ => [];

        public Func<AssistantNewItem, Result<Guid>>? CreateItemHandler { get; set; }

        public Task<Result<IReadOnlyList<AssistantItemMatch>>> SearchAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantItemMatch>>.Success(SearchHandler(query)));

        public Task<Result<IReadOnlyList<AssistantDestination>>> ListRecentDestinationsAsync(
            int limit,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success(
                RecentDestinations.Take(limit).ToArray()));

        public Task<Result<IReadOnlyList<AssistantDestination>>> FindDestinationsAsync(
            string query,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantDestination>>.Success(
                FindDestinationsHandler(query)));

        public Task<Result<IReadOnlyList<AssistantCategoryOption>>> ListCategoriesAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<IReadOnlyList<AssistantCategoryOption>>.Success([
                new(Guid.NewGuid(), "Comida")
                {
                    Fields = [new("brand", "Marca", HomeInventory.Domain.Catalog.CategoryFieldDataType.Text, [])]
                },
                new(Guid.NewGuid(), "Otros")
            ]));

        public Task<Result<Guid>> CreateItemAsync(
            AssistantNewItem item,
            CancellationToken cancellation_token = default)
        {
            if (CreateItemHandler is not null)
            {
                var custom = CreateItemHandler(item);
                if (custom.IsSuccess)
                {
                    CreatedItems.Add(item);
                }

                return Task.FromResult(custom);
            }

            CreatedItems.Add(item);
            return Task.FromResult(Result<Guid>.Success(Guid.NewGuid()));
        }

        public Task<Result> AddStockAsync(
            AssistantStockAddition addition,
            CancellationToken cancellation_token = default)
        {
            StockAdditions.Add(addition);
            return Task.FromResult(Result.Success());
        }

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
