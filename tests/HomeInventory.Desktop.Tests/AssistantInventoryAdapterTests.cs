using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Notifications;
using HomeInventory.Infrastructure.Storage;
using SkiaSharp;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class AssistantInventoryAdapterTests
{
    [Fact]
    public async Task PhotoLoadFlow_ConfirmAndCancel_PersistsItemsAndUpdatesFtsAndLots()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var alacena_id = await context.CreateFurnitureAsync(room_id, "Alacena");
        var estante_id = await context.CreateShelfAsync(alacena_id, "Estante 1");
        var heladera_id = await context.CreateFurnitureAsync(room_id, "Heladera");

        var adapter = new AssistantInventoryAdapter(context.Database, clock: context.Clock);
        var categories = await adapter.ListCategoriesAsync();
        Assert.True(categories.IsSuccess);
        Assert.Contains(categories.Value!, c => c.Name == "Comida" && c.Fields.Count > 0);
        Assert.Contains(categories.Value!, c => c.Name == "Otros");

        var recent = await adapter.ListRecentDestinationsAsync(5);
        Assert.True(recent.IsSuccess);
        Assert.Contains(recent.Value!, d => d.SpaceId == estante_id && d.Path == "Casa › Cocina › Alacena › Estante 1");
        Assert.Contains(recent.Value!, d => d.SpaceId == heladera_id && d.Path == "Casa › Cocina › Heladera");

        var gateway = new FakePhotoGateway(CreateJpegBytes(1800, 1200));
        var model = new FakePhotoModel(new AssistantPhotoAnalysis([
            new AssistantDetectedItem(
                "Coca-Cola 2.25L",
                "Comida",
                "Coca-Cola",
                2m,
                "unit",
                new DateOnly(2027, 3, 15),
                "7790895000416",
                Confidence: 0.95m)
        ]));
        var handler = new AssistantPhotoLoadHandler(
            gateway,
            new SkiaAssistantPhotoSanitizer(),
            model,
            adapter,
            context.Clock);

        // 1) Cancelación: no escribe nada en la base.
        var cancelled_start = await handler.StartFromPhotoAsync(500, CreatePhoto());
        Assert.True(cancelled_start.IsSuccess);
        var cancel_button = cancelled_start.Value![0].Buttons.First(b => b.Label == AssistantText.cancel_label);
        var cancel_result = await handler.HandleCallbackAsync(500, cancel_button.CallbackData);
        Assert.True(cancel_result.IsSuccess);
        var search_before = await adapter.SearchAsync("7790895000416");
        Assert.Empty(search_before.Value!);

        // 2) Confirmación real: crea el artículo, su primer lote y lo indexa en FTS5.
        var start = await handler.StartFromPhotoAsync(500, CreatePhoto());
        Assert.True(start.IsSuccess);
        var heladera_button = start.Value![0].Buttons.First(b => b.Label == "📍 Heladera");
        var preview = await handler.HandleCallbackAsync(500, heladera_button.CallbackData);
        Assert.True(preview.IsSuccess);
        var save_button = preview.Value![0].Buttons.First(b => b.Label == AssistantText.save_label);
        var confirmed = await handler.HandleCallbackAsync(500, save_button.CallbackData);
        Assert.True(confirmed.IsSuccess);

        var desktop_search = await context.Service.SearchAsync("Coca Cola");
        Assert.True(desktop_search.IsSuccess);
        var created_summary = Assert.Single(desktop_search.Value!.Results);
        Assert.Equal("Coca-Cola 2.25L", created_summary.Name);
        Assert.Equal(2m, created_summary.TotalQuantity);
        Assert.Equal("Casa › Cocina › Heladera", created_summary.LocationPath);

        // 3) Segunda foto del mismo producto: detecta duplicado por código de barras y suma stock.
        var duplicate_start = await handler.StartFromPhotoAsync(500, CreatePhoto());
        Assert.True(duplicate_start.IsSuccess);
        Assert.Contains("Coincide por código de barras", duplicate_start.Value![0].Text);
        var add_button = duplicate_start.Value[0].Buttons.First(b => b.Label == AssistantText.add_to_existing_label);
        // T-14.15: lo que se suma a un existente va junto a él sin preguntar el lugar.
        var dup_preview = await handler.HandleCallbackAsync(500, add_button.CallbackData);
        Assert.Contains("Destino: <b>Casa › Cocina › Heladera</b>", dup_preview.Value![0].Text);
        var dup_save = dup_preview.Value![0].Buttons.First(b => b.Label == AssistantText.save_label);
        var dup_confirmed = await handler.HandleCallbackAsync(500, dup_save.CallbackData);
        Assert.True(dup_confirmed.IsSuccess);

        var detail = await context.GetItemDetailAsync(created_summary.ItemId);
        Assert.Equal(4m, detail.StockLots.Sum(lot => lot.Quantity));
        Assert.Equal(UnitOfMeasure.Unit, detail.Item.Unit);

        // 4) FindDestinationsAsync desambigua nombres repetidos y ListRecentDestinationsAsync prioriza el último usado.
        var garaje_id = await context.CreateRoomAsync(home_id, "Garaje");
        var estante_garaje_id = await context.CreateFurnitureAsync(garaje_id, "Estante 1");
        var ambiguous = await adapter.FindDestinationsAsync("Estante 1");
        Assert.True(ambiguous.IsSuccess);
        Assert.Equal(2, ambiguous.Value!.Count);
        Assert.Contains(ambiguous.Value, d => d.SpaceId == estante_id);
        Assert.Contains(ambiguous.Value, d => d.SpaceId == estante_garaje_id);

        var recent_after = await adapter.ListRecentDestinationsAsync(5);
        Assert.True(recent_after.IsSuccess);
        Assert.Equal(heladera_id, recent_after.Value![0].SpaceId);
    }

    [Fact]
    public async Task PhotoLoadFlow_WithBox_StoresCroppedEncryptedPhotoAsPrimary()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateFurnitureAsync(room_id, "Heladera");
        var adapter = new AssistantInventoryAdapter(context.Database, clock: context.Clock);
        var model = new FakePhotoModel(new AssistantPhotoAnalysis([
            new AssistantDetectedItem(
                "Yogur",
                "Comida",
                null,
                1m,
                "unit",
                Confidence: 0.95m,
                Box: new AssistantBoundingBox(0, 0, 500, 250))
        ]));
        var handler = new AssistantPhotoLoadHandler(
            new FakePhotoGateway(CreateJpegBytes(1600, 1200)),
            new SkiaAssistantPhotoSanitizer(),
            model,
            adapter,
            context.Clock);

        var start = await handler.StartFromPhotoAsync(700, CreatePhoto());
        var preview = await handler.HandleCallbackAsync(
            700,
            start.Value![0].Buttons.First(b => b.Label == "📍 Heladera").CallbackData);
        var confirmed = await handler.HandleCallbackAsync(
            700,
            preview.Value![0].Buttons.First(b => b.Label == AssistantText.save_label).CallbackData);
        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);
        Assert.Contains("📸 foto recortada", confirmed.Value![0].Text);

        var summary = Assert.Single((await context.Service.SearchAsync("Yogur")).Value!.Results);
        var detail = await context.GetItemDetailAsync(summary.ItemId);
        Assert.NotNull(detail.PrimaryAttachmentId);

        string storage_path;
        await using (var db_context = context.Database.CreateContext())
        {
            storage_path = db_context.Attachments.Single().StoragePath;
        }

        var stored = await context.Database.CreatePhotoStorageService().ReadPhotoAsync(storage_path);
        Assert.NotNull(stored);
        using var decoded = SKBitmap.Decode(stored);
        // El recorte (un cuarto de ancho y la mitad de alto, más margen) es más chico que la foto.
        Assert.InRange(decoded.Width, 400, 500);
        Assert.InRange(decoded.Height, 600, 700);
    }

    [Fact]
    public async Task TextLoadFlow_ConfirmAndOptionalFields_PersistsAndListsFood()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateFurnitureAsync(room_id, "Heladera");

        var adapter = new AssistantInventoryAdapter(context.Database, clock: context.Clock);
        var conversations = new AssistantConversationStore();
        var handler = new AssistantTextLoadHandler(adapter, context.Clock, conversations);

        var start = await handler.StartFromTextAsync(
            600,
            "Guardá leche entera en la heladera");
        Assert.True(start.IsSuccess);
        Assert.Contains("Revisá antes de guardar", start.Value![0].Text);

        var save = start.Value![0].Buttons.First(button => button.Label == AssistantText.save_label);
        var saved = await handler.HandleCallbackAsync(600, save.CallbackData);
        Assert.True(saved.IsSuccess);
        Assert.Contains("Guardé", saved.Value![0].Text);

        var quantity_step = await handler.HandlePendingTextAsync(600, "15/12/2026");
        var liter_button = quantity_step.Value![0].Buttons.First(button => button.Label == "Litros (L)");
        await handler.HandleCallbackAsync(600, liter_button.CallbackData);
        await handler.HandlePendingTextAsync(600, "2");
        await handler.HandlePendingTextAsync(600, "Entera");

        var optional_token = conversations.GetOrCreate(600).Pending!.Token;
        for (var index = 0; index < 3; index++)
        {
            var skip = await handler.HandleCallbackAsync(
                600,
                "tsk:" + optional_token);
            Assert.True(skip.IsSuccess);
        }

        var search = await context.Service.SearchAsync("leche entera");
        Assert.True(search.IsSuccess);
        var summary = Assert.Single(search.Value!.Results);
        Assert.Equal(2m, summary.TotalQuantity);
        Assert.Equal("Casa › Cocina › Heladera", summary.LocationPath);

        var detail = await context.GetItemDetailAsync(summary.ItemId);
        Assert.Equal("Entera", detail.Item.Description);
        Assert.Equal(UnitOfMeasure.Liter, detail.Item.Unit);
        Assert.Equal(
            new DateOnly(2026, 12, 15),
            Assert.Single(detail.StockLots).ExpiryDate);

        var food = await adapter.ListFoodItemsAsync(10);
        Assert.True(food.IsSuccess);
        Assert.Contains(food.Value!, item =>
            item.Name == "leche entera" && item.Quantity == 2m);

        var categories = await adapter.ListCategoriesAsync();
        var otros = categories.Value!.First(category => category.Name == "Otros");
        var changed = await adapter.ChangeItemCategoryAsync(
            summary.ItemId,
            otros.CategoryId);
        Assert.True(changed.IsSuccess);
        var changed_detail = await context.GetItemDetailAsync(summary.ItemId);
        Assert.Equal("Otros", changed_detail.Item.CategoryName);
    }

    [Fact]
    public async Task Search_IgnoresCaseAccentsAndPartialWords_AndActionsPersist()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var living_id = await context.CreateRoomAsync(home_id, "Living");
        var garage_id = await context.CreateRoomAsync(home_id, "Garage");
        var item_id = await context.CreateItemAsync(
            living_id,
            "Mueble Marrón",
            quantity: 2m);
        var adapter = new AssistantInventoryAdapter(context.Database, clock: context.Clock);

        var lowercase = await adapter.SearchAsync("mueble marron");
        Assert.True(lowercase.IsSuccess);
        Assert.Contains(lowercase.Value!, match => match.ItemId == item_id);

        var uppercase = await adapter.SearchAsync("MUEBLE MARRÓN");
        Assert.True(uppercase.IsSuccess);
        Assert.Contains(uppercase.Value!, match => match.ItemId == item_id);

        var partial = await adapter.SearchAsync("marr");
        Assert.True(partial.IsSuccess);
        Assert.Contains(partial.Value!, match => match.ItemId == item_id);

        var moved = await adapter.MoveItemAsync(item_id, garage_id);
        Assert.True(moved.IsSuccess, moved.Error?.Message);
        var moved_detail = await context.GetItemDetailAsync(item_id);
        var active_lots = moved_detail.StockLots
            .Where(lot => lot.Quantity > 0)
            .ToArray();
        Assert.NotEmpty(active_lots);
        Assert.All(active_lots, lot => Assert.Equal("Garage", lot.SpaceName));

        var deleted = await adapter.DeleteItemAsync(item_id);
        Assert.True(deleted.IsSuccess, deleted.Error?.Message);
        var after_delete = await adapter.SearchAsync("mueble marron");
        Assert.True(after_delete.IsSuccess);
        Assert.DoesNotContain(after_delete.Value!, match => match.ItemId == item_id);

        var detail_after_delete = await context.Service.GetItemDetailAsync(item_id);
        Assert.True(detail_after_delete.IsFailure);
    }

    [Fact]
    public async Task ListExpiringAsync_ReturnsExpiredAndUpcomingLotsWithinHorizon()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var room_id = await context.CreateRoomAsync(home_id, "Cocina");
        var fridge_id = await context.CreateFurnitureAsync(room_id, "Heladera");
        var adapter = new AssistantInventoryAdapter(context.Database, clock: context.Clock);
        var today = DateOnly.FromDateTime(context.Clock.UtcNow.ToLocalTime().DateTime);

        var yogurt = await context.CreateItemAsync(fridge_id, "Yogur", 2);
        var milk = await context.CreateItemAsync(fridge_id, "Leche", 1, unit: UnitOfMeasure.Liter);
        var cheese = await context.CreateItemAsync(fridge_id, "Queso", 1);
        await context.CreateItemAsync(fridge_id, "Sal", 1);
        Assert.True((await adapter.SetItemExpiryAsync(yogurt, today.AddDays(-1))).IsSuccess);
        Assert.True((await adapter.SetItemExpiryAsync(milk, today.AddDays(2))).IsSuccess);
        Assert.True((await adapter.SetItemExpiryAsync(cheese, today.AddDays(40))).IsSuccess);

        var week = await adapter.ListExpiringAsync(7);

        Assert.True(week.IsSuccess, week.Error?.Message);
        Assert.Equal(today, week.Value!.Today);
        Assert.Equal(7, week.Value.Days);
        Assert.Equal(["Yogur", "Leche"], week.Value.Lots.Select(lot => lot.ItemName));
        var milk_lot = week.Value.Lots[1];
        Assert.Equal(1m, milk_lot.Quantity);
        Assert.Equal(UnitOfMeasure.Liter, milk_lot.Unit);
        Assert.Equal("Casa › Cocina › Heladera", milk_lot.LocationPath);

        var by_default = await adapter.ListExpiringAsync(null);
        Assert.Equal(AlertSettings.default_expiry_alert_days, by_default.Value!.Days);
        Assert.Equal(2, by_default.Value.Lots.Count);

        var month = await adapter.ListExpiringAsync(60);
        Assert.Equal(3, month.Value!.Lots.Count);
    }

    [Fact]
    public async Task LoanFlow_FromChat_CreatesContactLoanAndDiscountsStock()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var living_id = await context.CreateRoomAsync(home_id, "Living");
        var item_id = await context.CreateItemAsync(living_id, "Sillas plegables", quantity: 3m);
        var adapter = new AssistantInventoryAdapter(context.Database, clock: context.Clock);
        var handler = new AssistantLoanHandler(adapter, context.Clock);
        var today = DateOnly.FromDateTime(context.Clock.UtcNow.UtcDateTime);

        var started = await handler.StartAsync(100, "Prestale 2 sillas a Marta por una semana");
        Assert.True(started.IsSuccess, started.Error?.Message);
        Assert.Contains("Marta (contacto nuevo)", started.Value![0].Text);
        var confirm = started.Value![0].Buttons.Single(
            button => button.Label == AssistantText.confirm_lend_label);

        var lent = await handler.HandleCallbackAsync(100, confirm.CallbackData);

        Assert.True(lent.IsSuccess, lent.Error?.Message);
        Assert.Contains("Presté «Sillas plegables» a Marta", lent.Value![0].Text);
        var contacts = await adapter.ListContactsAsync();
        var marta = Assert.Single(contacts.Value!);
        Assert.Equal("Marta", marta.Name);
        var search = await adapter.SearchAsync("sillas");
        Assert.Equal(1m, search.Value!.Single(match => match.ItemId == item_id).TotalQuantity);

        await using var db_context = context.Database.CreateContext(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        var loans = await new HomeInventory.Application.Loans.ListLoansHandler(db_context, context.Clock)
            .HandleAsync(new HomeInventory.Application.Loans.ListLoansQuery());
        var loan = Assert.Single(loans.Value!);
        Assert.Equal(item_id, loan.ItemId);
        Assert.Equal(marta.ContactId, loan.ContactId);
        Assert.Equal(2m, loan.Quantity);
        Assert.Equal(today.AddDays(7), loan.ExpectedReturnDate);
    }

    [Fact]
    public async Task LoanReturnFlow_FromChat_ShowsLoanInSearchAndRestoresStock()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var garage_id = await context.CreateRoomAsync(home_id, "Garage");
        var item_id = await context.CreateItemAsync(garage_id, "Taladro", quantity: 1m);
        var adapter = new AssistantInventoryAdapter(context.Database, clock: context.Clock);
        var lend = new AssistantLoanHandler(adapter, context.Clock);
        var returns = new AssistantLoanReturnHandler(adapter, context.Clock);

        var lend_start = await lend.StartAsync(100, "Prestale el taladro a Juan por una semana");
        await lend.HandleCallbackAsync(
            100,
            lend_start.Value![0].Buttons.Single(button => button.Label == AssistantText.confirm_lend_label).CallbackData);

        var lent_match = (await adapter.SearchAsync("taladro")).Value!.Single(match => match.ItemId == item_id);
        Assert.Equal(0m, lent_match.TotalQuantity);
        Assert.Equal("Todo prestado", lent_match.LocationPath);
        var open_loan = Assert.Single(lent_match.OpenLoans);
        Assert.Equal("Juan", open_loan.ContactName);
        Assert.Equal("Casa › Garage", open_loan.OriginPath);

        var listed = await returns.ListAsync("¿Qué tengo prestado?");
        Assert.Contains("<b>Taladro</b> — 1 unidad · 👤 Juan", listed.Value![0].Text);

        var return_start = await returns.StartAsync(100, "Juan me devolvió el taladro");
        Assert.True(return_start.IsSuccess, return_start.Error?.Message);
        var returned = await returns.HandleCallbackAsync(
            100,
            return_start.Value![0].Buttons.Single(button => button.Label == AssistantText.confirm_return_label).CallbackData);

        Assert.Contains("Juan devolvió «Taladro»", returned.Value![0].Text);
        var back_match = (await adapter.SearchAsync("taladro")).Value!.Single(match => match.ItemId == item_id);
        Assert.Equal(1m, back_match.TotalQuantity);
        Assert.Empty(back_match.OpenLoans);
        Assert.Equal("Casa › Garage", back_match.LocationPath);
        Assert.Empty((await adapter.ListOpenLoansAsync()).Value!);
    }

    [Fact]
    public async Task ListNotificationsAsync_ReadsNotificationCenterOnRealDatabase()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var adapter = new AssistantInventoryAdapter(context.Database, clock: context.Clock);
        var handler = new AssistantQueryHandler(adapter, new FakePhotoModel(new AssistantPhotoAnalysis([])), context.Clock);

        var notifications = await adapter.ListNotificationsAsync();
        var reply = await handler.AnswerNotificationsAsync();

        Assert.True(notifications.IsSuccess, notifications.Error?.Message);
        Assert.True(reply.IsSuccess);
        Assert.Contains(notifications.Value!.Count == 0 ? "No tenés avisos pendientes" : "Tus avisos pendientes", reply.Value!.Text);
    }

    private static AssistantPhoto CreatePhoto() =>
        new("photo-1", "unique-1", 4096, "image/jpeg", 1800, 1200);

    private static byte[] CreateJpegBytes(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.DarkOrange);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    private sealed class FakePhotoGateway(byte[] bytes) : ITelegramGateway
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
                new AssistantPhotoContent([.. bytes], "image/jpeg")));

        public Task<Result<AssistantAudioContent>> DownloadVoiceAsync(
            string file_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantAudioContent>.Success(
                new AssistantAudioContent([.. bytes], "audio/ogg")));
    }

    private sealed class FakePhotoModel(AssistantPhotoAnalysis analysis) : IAssistantModel
    {
        public Task<Result<AssistantInterpretation>> InterpretAsync(
            string text,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantInterpretation>.Success(
                new AssistantInterpretation(AssistantIntent.Unknown, text)));

        public Task<Result<AssistantPhotoAnalysis>> AnalyzePhotoAsync(
            AssistantPhotoContent photo,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantPhotoAnalysis>.Success(analysis));

        public Task<Result<AssistantMealSuggestions>> SuggestMealsAsync(
            IReadOnlyList<AssistantFoodItem> items,
            AssistantMealOptions? options = null,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<AssistantMealSuggestions>.Success(
                new AssistantMealSuggestions([])));

        public Task<Result<string>> TranscribeAudioAsync(
            AssistantAudioContent audio,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result<string>.Success(
                "guardá leche en la heladera"));
    }
}
