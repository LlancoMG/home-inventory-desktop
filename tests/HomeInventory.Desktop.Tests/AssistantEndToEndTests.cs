using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Application.Loans;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Users;
using HomeInventory.Infrastructure.Gemini;
using HomeInventory.Infrastructure.Security;
using HomeInventory.Infrastructure.Telegram;
using SkiaSharp;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Pruebas integrales del asistente (T-14.07). Cada prueba arma la cadena
/// completa: <see cref="AssistantHostService"/> real, <see cref="TelegramGateway"/>
/// y <see cref="GeminiAssistantModel"/> reales sobre <see cref="HttpMessageHandler"/>
/// falsos (sin red) y la base SQLite real de la app. Así se verifica lo que no
/// cubren las pruebas por componente: el JSON de Telegram que llega al bucle de
/// long polling, el pedido que sale hacia Gemini, los botones que vuelven al
/// chat y lo que queda escrito en la base.
/// </summary>
public sealed class AssistantEndToEndTests
{
    private const long chat_id = 100;
    private const long telegram_user_id = 200;

    // Valores de prueba, con el formato real pero sin validez.
    private const string telegram_token = "123456789:TEST-TOKEN-SIN-VALIDEZ-ABCDEFGHIJ";
    private const string gemini_key = "AIzaTEST-CLAVE-SIN-VALIDEZ";

    private static readonly Guid linked_user_id =
        Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task Query_DirectPhrase_AnswersFromLocalSearchWithinBudgetAndWithoutGemini()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var garage_id = await context.CreateRoomAsync(home_id, "Garaje");
        var shelf_id = await context.CreateFurnitureAsync(garage_id, "Estantería");
        await context.CreateItemAsync(shelf_id, "Taladro", 1, "Herramientas");
        await using var bot = await AssistantBot.StartAsync(context);

        var stopwatch = Stopwatch.StartNew();
        var replies = await bot.SendTextAsync("¿Dónde está el taladro?");
        stopwatch.Stop();

        var reply = Assert.Single(replies);
        Assert.Contains("Taladro", reply.Text);
        Assert.Contains("Garaje", reply.Text);
        Assert.Equal("HTML", reply.ParseMode);
        Assert.Empty(bot.Gemini.Requests);
        // Presupuesto del documento 11: consulta sin IA en menos de 1 s.
        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(1),
            $"La consulta tardó {stopwatch.ElapsedMilliseconds} ms.");
        bot.AssertOnlyTelegramHostWasCalled();
    }

    [Fact]
    public async Task Query_UnknownWord_UsesGeminiSynonymsAndSendsKeyOnlyInHeader()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var garage_id = await context.CreateRoomAsync(home_id, "Garaje");
        var shelf_id = await context.CreateFurnitureAsync(garage_id, "Estantería");
        await context.CreateItemAsync(shelf_id, "Taladro", 1, "Herramientas");
        await using var bot = await AssistantBot.StartAsync(context);
        bot.Gemini.EnqueueJson(
            GeminiCall.Interpretation,
            """{"intent":"find_item","query":"taladro","synonyms":["taladro","agujereadora"]}""");

        var replies = await bot.SendTextAsync("¿Dónde dejé la perforadora?");

        Assert.Contains(replies, reply => reply.Text.Contains("Taladro", StringComparison.Ordinal));
        var request = Assert.Single(bot.Gemini.Requests);
        Assert.Equal(GeminiCall.Interpretation, request.Call);
        Assert.Contains("perforadora", request.UserText);
        Assert.Equal(gemini_key, request.ApiKeyHeader);
        Assert.DoesNotContain(gemini_key, request.Uri.ToString(), StringComparison.Ordinal);
        Assert.Contains(GeminiAssistantModel.default_model, request.Uri.AbsolutePath);
        // La consulta a Gemini solo lleva la frase; nunca datos del inventario.
        Assert.DoesNotContain("Garaje", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TextLoad_PhraseWithQuantity_PersistsAfterSaveAndNotBefore()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateFurnitureAsync(kitchen_id, "Heladera");
        await using var bot = await AssistantBot.StartAsync(context);

        var preview = await bot.SendTextAsync("Agregá 2 leches en la heladera");

        Assert.Contains(preview, reply => reply.Text.Contains("Revisá antes de guardar", StringComparison.Ordinal));
        Assert.Empty((await context.Service.SearchAsync("leche")).Value!.Results);

        var saved = await bot.PressAsync(AssistantText.save_label);
        Assert.Contains(saved, reply => reply.Text.Contains("Guardé", StringComparison.Ordinal));
        await bot.PressAsync(AssistantText.finish_label);

        var result = Assert.Single((await context.Service.SearchAsync("leche")).Value!.Results);
        Assert.Equal(2m, result.TotalQuantity);
        Assert.Equal("Casa › Cocina › Heladera", result.LocationPath);
        Assert.Empty(bot.Gemini.Requests);
    }

    [Fact]
    public async Task PhotoLoad_TelegramFile_SanitizesAnalyzesAndPersistsCroppedPhoto()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateFurnitureAsync(kitchen_id, "Heladera");
        await using var bot = await AssistantBot.StartAsync(context);
        bot.Gemini.EnqueueJson(
            GeminiCall.Photo,
            """
            {"items":[{"name":"Yogur de frutilla","category":"Comida","quantity":4,
              "unit":"unit","expiryDate":"2026-11-20","confidence":0.93,
              "box_2d":[100,100,600,500]}]}
            """);

        var stopwatch = Stopwatch.StartNew();
        var start = await bot.SendPhotoAsync(CreateJpegBytes(3000, 2000));
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(20),
            $"La foto tardó {stopwatch.ElapsedMilliseconds} ms hasta la propuesta.");
        Assert.Contains(start, reply => reply.Text.Contains("Yogur de frutilla", StringComparison.Ordinal));
        var photo_request = Assert.Single(bot.Gemini.Requests);
        using (var sent_image = SKBitmap.Decode(photo_request.InlineData!))
        {
            // Lo que sale hacia Google es la foto saneada: 1600 px como máximo.
            Assert.NotNull(sent_image);
            Assert.True(Math.Max(sent_image.Width, sent_image.Height) <= 1600);
        }

        await bot.PressAsync("📍 Heladera");
        Assert.Empty((await context.Service.SearchAsync("yogur")).Value!.Results);
        await bot.PressAsync(AssistantText.save_label);

        var created = Assert.Single((await context.Service.SearchAsync("yogur")).Value!.Results);
        Assert.Equal(4m, created.TotalQuantity);
        var detail = await context.GetItemDetailAsync(created.ItemId);
        Assert.NotNull(detail.PrimaryAttachmentId);
    }

    [Fact]
    public async Task PhotoLoad_Cancel_WritesNothing()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateFurnitureAsync(kitchen_id, "Heladera");
        await using var bot = await AssistantBot.StartAsync(context);
        bot.Gemini.EnqueueJson(
            GeminiCall.Photo,
            """{"items":[{"name":"Manteca","quantity":1,"unit":"unit","confidence":0.9,"box_2d":[0,0,500,500]}]}""");

        await bot.SendPhotoAsync(CreateJpegBytes(800, 600));
        var cancelled = await bot.PressAsync(AssistantText.cancel_label);

        Assert.Contains(cancelled, reply => reply.Text.Contains("cancelada", StringComparison.OrdinalIgnoreCase));
        Assert.Empty((await context.Service.SearchAsync("manteca")).Value!.Results);
    }

    [Fact]
    public async Task VoiceNote_TranscribedPhrase_RunsTextLoadAndPersists()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        await context.CreateFurnitureAsync(kitchen_id, "Alacena");
        await using var bot = await AssistantBot.StartAsync(context);
        bot.Gemini.EnqueueText(GeminiCall.Transcription, "Agregá 3 paquetes de fideos en la alacena");

        var replies = await bot.SendVoiceAsync([0x4F, 0x67, 0x67, 0x53, 1, 2, 3, 4], duration_seconds: 4);

        Assert.StartsWith(AssistantText.icon_voice + " Entendí", replies[0].Text);
        Assert.Contains(replies, reply => reply.Text.Contains("Revisá antes de guardar", StringComparison.Ordinal));
        var transcription = Assert.Single(bot.Gemini.Requests);
        Assert.Equal(GeminiCall.Transcription, transcription.Call);
        Assert.StartsWith("audio/", transcription.InlineMimeType);

        await bot.PressAsync(AssistantText.save_label);
        await bot.PressAsync(AssistantText.finish_label);

        var created = Assert.Single((await context.Service.SearchAsync("fideos")).Value!.Results);
        Assert.Equal(3m, created.TotalQuantity);
        Assert.Equal("Casa › Cocina › Alacena", created.LocationPath);
    }

    [Fact]
    public async Task MoveAndDelete_ConfirmedByButtons_UpdateDatabase()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var garage_id = await context.CreateRoomAsync(home_id, "Garaje");
        var shelf_id = await context.CreateFurnitureAsync(garage_id, "Estantería");
        var laundry_id = await context.CreateRoomAsync(home_id, "Lavadero");
        await context.CreateFurnitureAsync(laundry_id, "Armario");
        await context.CreateItemAsync(shelf_id, "Martillo", 1, "Herramientas");
        await context.CreateItemAsync(shelf_id, "Serrucho", 1, "Herramientas");
        await using var bot = await AssistantBot.StartAsync(context);

        var move = await bot.SendTextAsync("Mové el martillo al armario");
        Assert.Contains(move, reply => reply.Text.Contains("¿Mover «Martillo»?", StringComparison.Ordinal));
        await bot.PressAsync(AssistantText.confirm_move_label);

        var moved = Assert.Single((await context.Service.SearchAsync("martillo")).Value!.Results);
        Assert.Equal("Casa › Lavadero › Armario", moved.LocationPath);

        var delete = await bot.SendTextAsync("Eliminá el serrucho");
        Assert.Contains(delete, reply => reply.Text.Contains("¿Eliminar «Serrucho»?", StringComparison.Ordinal));
        Assert.Single((await context.Service.SearchAsync("serrucho")).Value!.Results);
        await bot.PressAsync(AssistantText.confirm_delete_label);

        Assert.Empty((await context.Service.SearchAsync("serrucho")).Value!.Results);
        Assert.Empty(bot.Gemini.Requests);
    }

    [Fact]
    public async Task Loan_LendListAndReturn_RoundTripsThroughChat()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var garage_id = await context.CreateRoomAsync(home_id, "Garaje");
        var shelf_id = await context.CreateFurnitureAsync(garage_id, "Estantería");
        await context.CreateItemAsync(shelf_id, "Taladro", 1, "Herramientas");
        await using var bot = await AssistantBot.StartAsync(context);

        await bot.SendTextAsync("Prestale el taladro a Juan por una semana");
        await bot.PressUntilAsync(AssistantText.confirm_lend_label);
        var lent = await bot.PressAsync(AssistantText.confirm_lend_label);
        Assert.Contains(lent, reply => reply.Text.Contains("Juan", StringComparison.Ordinal));

        var loan = Assert.Single(await ListOpenLoansAsync(context));
        Assert.Equal("Juan", loan.ContactName);

        var listed = await bot.SendTextAsync("/prestamos");
        Assert.Contains(listed, reply => reply.Text.Contains("Taladro", StringComparison.Ordinal));

        await bot.SendTextAsync("Juan me devolvió el taladro");
        await bot.PressUntilAsync(AssistantText.confirm_return_label);
        await bot.PressAsync(AssistantText.confirm_return_label);

        Assert.Empty(await ListOpenLoansAsync(context));
        var back = Assert.Single((await context.Service.SearchAsync("taladro")).Value!.Results);
        Assert.Equal(1m, back.TotalQuantity);
        Assert.Empty(bot.Gemini.Requests);
    }

    [Fact]
    public async Task Roles_ChatLinkedToReadOnlyAccount_CanQueryButCannotSave()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var kitchen_id = await context.CreateRoomAsync(home_id, "Cocina");
        var fridge_id = await context.CreateFurnitureAsync(kitchen_id, "Heladera");
        await context.CreateItemAsync(fridge_id, "Manteca");
        var session = new SessionService(context.Database, new Pbkdf2PasswordHasher());
        await session.RegisterAsync("ana", null, "clave1234");
        var reader = (await session.RegisterAsync("lector", null, "clave1234")).Value!;
        await session.LoginAsync("ana", "clave1234");
        Assert.True((await session.ChangeRoleAsync(reader.Id, UserRole.ReadOnly)).IsSuccess);
        await using var bot = await AssistantBot.StartAsync(context, linked_account_id: reader.Id);

        var query = await bot.SendTextAsync("¿Dónde está la manteca?");
        Assert.Contains(query, reply => reply.Text.Contains("Heladera", StringComparison.Ordinal));

        await bot.SendTextAsync("Agregá 2 leches en la heladera");
        var saved = await bot.PressAsync(AssistantText.save_label);

        // La persistencia rechaza el guardado (documento 10, sección 4): el chat
        // recibe un aviso y no queda nada escrito.
        Assert.NotEmpty(saved);
        Assert.DoesNotContain(saved, reply => reply.Text.Contains("Guardé", StringComparison.Ordinal));
        Assert.Empty((await context.Service.SearchAsync("leche")).Value!.Results);
    }

    [Fact]
    public async Task Budget_EleventhPhotoOfTheDay_IsRejectedBeforeDownloadAndGemini()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var limiter = new AssistantRateLimiter();
        for (var index = 0; index < AssistantRateLimiter.photos_per_day; index++)
        {
            limiter.Check(telegram_user_id, is_photo: true, context.Clock.UtcNow);
        }

        await using var bot = await AssistantBot.StartAsync(context, limiter);

        var replies = await bot.SendPhotoAsync(CreateJpegBytes(400, 300));

        var reply = Assert.Single(replies);
        Assert.Contains("fotos", reply.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(bot.Gemini.Requests);
        Assert.DoesNotContain(bot.Telegram.Requests, uri => uri.AbsolutePath.Contains("getFile", StringComparison.Ordinal));
        Assert.Equal("rate_limited", bot.Audit.Entries[^1].Result);
    }

    [Fact]
    public async Task Budget_GeminiQuotaExhausted_RepliesClearlyAndKeepsLocalQueriesWorking()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var home_id = await context.CreateHomeAsync("Casa");
        var garage_id = await context.CreateRoomAsync(home_id, "Garaje");
        var shelf_id = await context.CreateFurnitureAsync(garage_id, "Estantería");
        await context.CreateItemAsync(shelf_id, "Taladro", 1, "Herramientas");
        await using var bot = await AssistantBot.StartAsync(context);
        bot.Gemini.AlwaysFailWith = HttpStatusCode.TooManyRequests;

        var quota = await bot.SendTextAsync("¿Dónde dejé la perforadora?");

        var quota_reply = Assert.Single(quota);
        Assert.Contains("No pude consultar a Gemini", quota_reply.Text);
        Assert.Contains(AssistantModelErrors.RateLimited.Message, quota_reply.Text);
        Assert.Equal(
            1 + new GeminiAssistantModelOptions().RetryCount,
            bot.Gemini.Requests.Count);
        Assert.Equal(AssistantHostState.Running, bot.Host.Status.State);

        var local = await bot.SendTextAsync("¿Dónde está el taladro?");
        Assert.Contains(local, reply => reply.Text.Contains("Garaje", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Budget_MessagesPerMinute_LimitsTheNextMessage()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await using var bot = await AssistantBot.StartAsync(context);

        for (var index = 0; index < AssistantRateLimiter.messages_per_minute; index++)
        {
            await bot.SendTextAsync("/ayuda");
        }

        var limited = Assert.Single(await bot.SendTextAsync("/ayuda"));

        Assert.Contains("demasiados mensajes", limited.Text);
        Assert.Equal("rate_limited", bot.Audit.Entries[^1].Result);
    }

    [Fact]
    public async Task Privacy_AuditAndUpdateStore_NeverContainSecretsOrMessageText()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await using var bot = await AssistantBot.StartAsync(context, use_json_update_store: true);

        await bot.SendTextAsync("Guardá el número secreto 4242 en la heladera");
        await bot.SendTextAsync("/cancelar");

        var serialized_audit = JsonSerializer.Serialize(bot.Audit.Entries);
        Assert.DoesNotContain("4242", serialized_audit, StringComparison.Ordinal);
        Assert.DoesNotContain(telegram_token, serialized_audit, StringComparison.Ordinal);
        Assert.DoesNotContain(gemini_key, serialized_audit, StringComparison.Ordinal);
        var store_text = await File.ReadAllTextAsync(
            Path.Combine(context.DataDirectory, JsonTelegramUpdateStore.file_name));
        Assert.DoesNotContain("4242", store_text, StringComparison.Ordinal);
        Assert.DoesNotContain(telegram_token, store_text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Host_StartAndStop_WithinBudgetAndDeletesWebhookFirst()
    {
        await using var context = await DesktopTestContext.CreateAsync();

        var stopwatch = Stopwatch.StartNew();
        var bot = await AssistantBot.StartAsync(context);
        stopwatch.Stop();

        // Presupuesto del documento 11: el bot arranca en menos de 2 s sin bloquear.
        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(2),
            $"El arranque tardó {stopwatch.ElapsedMilliseconds} ms.");
        Assert.Contains("deleteWebhook", bot.Telegram.Requests[0].AbsolutePath);

        await bot.DisposeAsync();

        Assert.Equal(AssistantHostState.Stopped, bot.Host.Status.State);
    }

    private static async Task<IReadOnlyList<LoanDto>> ListOpenLoansAsync(DesktopTestContext context)
    {
        var loans = await context.Service.GetLoansAsync();
        Assert.True(loans.IsSuccess, loans.Error?.Message);
        return loans.Value!.Where(loan => loan.ReturnedAtUtc is null).ToArray();
    }

    private static byte[] CreateJpegBytes(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.SteelBlue);
        using var paint = new SKPaint { Color = SKColors.White };
        canvas.DrawRect(width / 4f, height / 4f, width / 3f, height / 3f, paint);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    /// <summary>
    /// Arma el host con los clientes HTTP reales sobre servidores falsos y ofrece
    /// operaciones de chat: escribir, tocar un botón, mandar foto o nota de voz.
    /// Cada operación espera la entrada de auditoría, que el host escribe después
    /// de enviar todas las respuestas del mensaje.
    /// </summary>
    private sealed class AssistantBot : IAsyncDisposable
    {
        private readonly HttpClient _telegram_http;
        private readonly HttpClient _gemini_http;
        private long _next_update_id = 1;
        private IReadOnlyList<SentMessage> _last_replies = [];
        private bool _disposed;

        private AssistantBot(
            AssistantHostService host,
            FakeTelegramServer telegram,
            FakeGeminiServer gemini,
            RecordingAuditLog audit,
            HttpClient telegram_http,
            HttpClient gemini_http)
        {
            Host = host;
            Telegram = telegram;
            Gemini = gemini;
            Audit = audit;
            _telegram_http = telegram_http;
            _gemini_http = gemini_http;
        }

        public AssistantHostService Host { get; }

        public FakeTelegramServer Telegram { get; }

        public FakeGeminiServer Gemini { get; }

        public RecordingAuditLog Audit { get; }

        public static async Task<AssistantBot> StartAsync(
            DesktopTestContext context,
            AssistantRateLimiter? rate_limiter = null,
            bool use_json_update_store = false,
            Guid? linked_account_id = null)
        {
            var telegram = new FakeTelegramServer();
            var gemini = new FakeGeminiServer();
            var audit = new RecordingAuditLog();
            var telegram_http = new HttpClient(telegram);
            var gemini_http = new HttpClient(gemini)
            {
                BaseAddress = new Uri(GeminiAssistantModel.base_address)
            };
            var access_store = new MemoryAccessStore(new AssistantAccessSettings(
                true,
                false,
                AssistantAccessSettings.default_model,
                [
                    new AssistantChatAccess(
                        chat_id,
                        telegram_user_id,
                        "Ana",
                        linked_account_id ?? linked_user_id,
                        false,
                        context.Clock.UtcNow)
                    {
                        // El resumen diario tiene sus propias pruebas; acá no interfiere.
                        LastSummaryDate = DateOnly.MaxValue
                    }
                ]));
            ITelegramUpdateStore update_store = use_json_update_store
                ? new JsonTelegramUpdateStore(
                    Path.Combine(context.DataDirectory, JsonTelegramUpdateStore.file_name))
                : new InMemoryTelegramUpdateStore();
            var host = new AssistantHostService(
                context.Database,
                new MemorySecretStore(),
                new AssistantAccessService(access_store),
                new AssistantPairingService(),
                rate_limiter ?? new AssistantRateLimiter(),
                audit,
                context.Clock,
                token => new TelegramGateway(telegram_http, token, update_store),
                (key, model) => new GeminiAssistantModel(
                    gemini_http,
                    new GeminiAssistantModelOptions { ApiKey = key, Model = model },
                    new NoDelay()));
            await host.StartAsync();
            Assert.Equal(AssistantHostState.Running, host.Status.State);
            return new AssistantBot(host, telegram, gemini, audit, telegram_http, gemini_http);
        }

        public Task<IReadOnlyList<SentMessage>> SendTextAsync(string text)
        {
            var update_id = _next_update_id++;
            return DeliverAsync(new JsonObject
            {
                ["update_id"] = update_id,
                ["message"] = CreateMessage(update_id, message => message["text"] = text)
            });
        }

        public Task<IReadOnlyList<SentMessage>> SendPhotoAsync(byte[] jpeg)
        {
            var update_id = _next_update_id++;
            var file_id = $"photo-{update_id}";
            Telegram.Files[file_id] = ($"photos/file_{update_id}.jpg", jpeg);
            return DeliverAsync(new JsonObject
            {
                ["update_id"] = update_id,
                ["message"] = CreateMessage(update_id, message => message["photo"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["file_id"] = file_id,
                        ["file_unique_id"] = $"u-{file_id}",
                        ["width"] = 1280,
                        ["height"] = 960,
                        ["file_size"] = jpeg.Length
                    }
                })
            });
        }

        public Task<IReadOnlyList<SentMessage>> SendVoiceAsync(byte[] audio, int duration_seconds)
        {
            var update_id = _next_update_id++;
            var file_id = $"voice-{update_id}";
            Telegram.Files[file_id] = ($"voice/file_{update_id}.oga", audio);
            return DeliverAsync(new JsonObject
            {
                ["update_id"] = update_id,
                ["message"] = CreateMessage(update_id, message => message["voice"] = new JsonObject
                {
                    ["file_id"] = file_id,
                    ["file_unique_id"] = $"u-{file_id}",
                    ["duration"] = duration_seconds,
                    ["mime_type"] = "audio/ogg",
                    ["file_size"] = audio.Length
                })
            });
        }

        /// <summary>Toca el botón con esa etiqueta en las últimas respuestas.</summary>
        public Task<IReadOnlyList<SentMessage>> PressAsync(string label)
        {
            var button = _last_replies
                .SelectMany(reply => reply.Buttons)
                .LastOrDefault(candidate => candidate.Label == label);
            Assert.True(
                button is not null,
                $"No apareció el botón «{label}». Última respuesta:\n{Describe(_last_replies)}");
            var update_id = _next_update_id++;
            return DeliverAsync(new JsonObject
            {
                ["update_id"] = update_id,
                ["callback_query"] = new JsonObject
                {
                    ["id"] = $"cb-{update_id}",
                    ["from"] = CreateUser(),
                    ["message"] = new JsonObject
                    {
                        ["message_id"] = update_id,
                        ["chat"] = new JsonObject { ["id"] = chat_id, ["type"] = "private" },
                        ["date"] = 1
                    },
                    ["data"] = button!.CallbackData
                }
            });
        }

        /// <summary>
        /// Avanza por los pasos de botones de un flujo (elegir artículo, lote,
        /// cantidad, contacto, fecha o destino) tocando siempre la primera opción
        /// hasta que aparezca el botón buscado.
        /// </summary>
        public async Task PressUntilAsync(string label, int maximum_steps = 8)
        {
            for (var step = 0; step < maximum_steps; step++)
            {
                var buttons = _last_replies.SelectMany(reply => reply.Buttons).ToArray();
                if (buttons.Any(button => button.Label == label))
                {
                    return;
                }

                var option = buttons.FirstOrDefault(button =>
                    button.Label != AssistantText.cancel_label &&
                    button.Label != AssistantText.back_label);
                Assert.True(
                    option is not null,
                    $"El flujo se quedó sin opciones antes de «{label}». Última respuesta:\n{Describe(_last_replies)}");
                await PressAsync(option!.Label);
            }

            Assert.Fail($"No se llegó a «{label}» en {maximum_steps} pasos.\n{Describe(_last_replies)}");
        }

        public void AssertOnlyTelegramHostWasCalled() =>
            Assert.All(
                Telegram.Requests,
                uri => Assert.Equal("api.telegram.org", uri.Host));

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            await Host.StopAsync();
            _telegram_http.Dispose();
            _gemini_http.Dispose();
        }

        private async Task<IReadOnlyList<SentMessage>> DeliverAsync(JsonObject update)
        {
            var audits_before = Audit.Entries.Count;
            var sent_before = Telegram.Sent.Count;
            Telegram.EnqueueUpdate(update);
            await WaitUntilAsync(
                () => Audit.Entries.Count > audits_before,
                $"El bot no terminó de procesar el update {update["update_id"]}.");
            _last_replies = Telegram.Sent.Skip(sent_before).ToArray();
            return _last_replies;
        }

        private static JsonObject CreateMessage(long update_id, Action<JsonObject> fill)
        {
            var message = new JsonObject
            {
                ["message_id"] = update_id,
                ["from"] = CreateUser(),
                ["chat"] = new JsonObject { ["id"] = chat_id, ["type"] = "private" },
                ["date"] = 1
            };
            fill(message);
            return message;
        }

        private static JsonObject CreateUser() => new()
        {
            ["id"] = telegram_user_id,
            ["is_bot"] = false,
            ["first_name"] = "Ana"
        };

        private static string Describe(IReadOnlyList<SentMessage> replies) =>
            string.Join(
                "\n---\n",
                replies.Select(reply =>
                    reply.Text + "\n[" + string.Join(" | ", reply.Buttons.Select(button => button.Label)) + "]"));

        private static async Task WaitUntilAsync(Func<bool> condition, string message)
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException(message);
                }

                await Task.Delay(10);
            }
        }
    }

    private sealed record SentButton(string Label, string CallbackData);

    private sealed record SentMessage(string Text, string? ParseMode, IReadOnlyList<SentButton> Buttons);

    /// <summary>
    /// Imita la Bot API de Telegram: <c>getUpdates</c> queda esperando hasta que
    /// la prueba encola un update (como el long polling real), y registra los
    /// mensajes enviados con sus botones.
    /// </summary>
    private sealed class FakeTelegramServer : HttpMessageHandler
    {
        private readonly ConcurrentQueue<JsonObject> _updates = new();
        private readonly SemaphoreSlim _signal = new(0);
        private readonly ConcurrentQueue<SentMessage> _sent = new();
        private readonly ConcurrentQueue<Uri> _requests = new();

        public ConcurrentDictionary<string, (string Path, byte[] Bytes)> Files { get; } = new();

        public IReadOnlyList<SentMessage> Sent => _sent.ToArray();

        public IReadOnlyList<Uri> Requests => _requests.ToArray();

        public void EnqueueUpdate(JsonObject update)
        {
            _updates.Enqueue(update);
            _signal.Release();
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            _requests.Enqueue(uri);
            var path = uri.AbsolutePath;
            if (path.StartsWith("/file/", StringComparison.Ordinal))
            {
                var file = Files.Values.FirstOrDefault(candidate => path.EndsWith("/" + candidate.Path, StringComparison.Ordinal));
                return file.Bytes is null
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        // Telegram responde así de verdad (T-14.10).
                        Content = new ByteArrayContent(file.Bytes)
                        {
                            Headers = { ContentType = new("application/octet-stream") }
                        }
                    };
            }

            var method = path[(path.LastIndexOf('/') + 1)..];
            switch (method)
            {
                case "deleteWebhook":
                case "answerCallbackQuery":
                    return Json("""{"ok":true,"result":true}""");
                case "getUpdates":
                    await _signal.WaitAsync(cancellationToken);
                    var batch = new JsonArray();
                    while (_updates.TryDequeue(out var update))
                    {
                        batch.Add(update);
                    }

                    return Json(new JsonObject { ["ok"] = true, ["result"] = batch }.ToJsonString());
                case "sendMessage":
                    var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
                    var buttons = body["reply_markup"]?["inline_keyboard"]?.AsArray()
                        .SelectMany(row => row!.AsArray())
                        .Select(button => new SentButton(
                            button!["text"]!.GetValue<string>(),
                            button["callback_data"]!.GetValue<string>()))
                        .ToArray() ?? [];
                    _sent.Enqueue(new SentMessage(
                        body["text"]!.GetValue<string>(),
                        body["parse_mode"]?.GetValue<string>(),
                        buttons));
                    return Json("""{"ok":true,"result":{"message_id":1}}""");
                case "getFile":
                    var file_id = Uri.UnescapeDataString(uri.Query.Split("file_id=")[1]);
                    if (!Files.TryGetValue(file_id, out var stored))
                    {
                        return Json("""{"ok":false,"error_code":400,"description":"file not found"}""", HttpStatusCode.BadRequest);
                    }

                    return Json(new JsonObject
                    {
                        ["ok"] = true,
                        ["result"] = new JsonObject
                        {
                            ["file_id"] = file_id,
                            ["file_unique_id"] = "u-" + file_id,
                            ["file_size"] = stored.Bytes.Length,
                            ["file_path"] = stored.Path
                        }
                    }.ToJsonString());
                default:
                    return Json("""{"ok":false,"error_code":404,"description":"Not Found"}""", HttpStatusCode.NotFound);
            }
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private enum GeminiCall
    {
        Interpretation,
        Photo,
        Transcription,
        Meals
    }

    private sealed record GeminiRequest(
        GeminiCall Call,
        Uri Uri,
        string? ApiKeyHeader,
        string Body,
        string UserText,
        byte[]? InlineData,
        string? InlineMimeType);

    /// <summary>
    /// Imita <c>generateContent</c>: reconoce la operación por la instrucción de
    /// sistema y devuelve la respuesta encolada por la prueba. Sin respuesta
    /// encolada contesta 500, así una llamada inesperada se nota.
    /// </summary>
    private sealed class FakeGeminiServer : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<GeminiCall, ConcurrentQueue<string>> _responses = new();
        private readonly ConcurrentQueue<GeminiRequest> _requests = new();

        public IReadOnlyList<GeminiRequest> Requests => _requests.ToArray();

        public HttpStatusCode? AlwaysFailWith { get; set; }

        public void EnqueueJson(GeminiCall call, string json) => EnqueueText(call, json);

        public void EnqueueText(GeminiCall call, string text) =>
            _responses.GetOrAdd(call, _ => new ConcurrentQueue<string>()).Enqueue(text);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var root = JsonNode.Parse(body)!;
            var instruction = root["systemInstruction"]?["parts"]?[0]?["text"]?.GetValue<string>() ?? string.Empty;
            var call = instruction.Contains("Analizá la foto", StringComparison.Ordinal) ? GeminiCall.Photo
                : instruction.Contains("transcriptor", StringComparison.Ordinal) ? GeminiCall.Transcription
                : instruction.Contains("cocina", StringComparison.Ordinal) ? GeminiCall.Meals
                : GeminiCall.Interpretation;
            var parts = root["contents"]![0]!["parts"]!.AsArray();
            var user_text = string.Join(
                "\n",
                parts.Select(part => part?["text"]?.GetValue<string>()).Where(text => text is not null));
            var inline = parts.Select(part => part?["inline_data"]).FirstOrDefault(data => data is not null);
            _requests.Enqueue(new GeminiRequest(
                call,
                request.RequestUri!,
                request.Headers.TryGetValues("x-goog-api-key", out var keys) ? keys.Single() : null,
                body,
                user_text,
                inline is null ? null : Convert.FromBase64String(inline["data"]!.GetValue<string>()),
                inline?["mime_type"]?.GetValue<string>()));

            if (AlwaysFailWith is { } failure)
            {
                return new HttpResponseMessage(failure)
                {
                    Content = new StringContent(
                        """{"error":{"code":429,"status":"RESOURCE_EXHAUSTED"}}""",
                        Encoding.UTF8,
                        "application/json")
                };
            }

            if (!_responses.TryGetValue(call, out var queue) || !queue.TryDequeue(out var text))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            var response = new JsonObject
            {
                ["candidates"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["content"] = new JsonObject
                        {
                            ["parts"] = new JsonArray { new JsonObject { ["text"] = text } }
                        },
                        ["finishReason"] = "STOP"
                    }
                }
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response.ToJsonString(), Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class NoDelay : IGeminiDelay
    {
        public Task WaitAsync(TimeSpan delay, CancellationToken cancellation_token) => Task.CompletedTask;
    }

    private sealed class MemorySecretStore : IAssistantSecretStore
    {
        public Task<AssistantSecretStatus> GetStatusAsync(CancellationToken cancellation_token = default) =>
            Task.FromResult(new AssistantSecretStatus(
                true,
                true,
                AssistantSecretRules.Mask(telegram_token),
                AssistantSecretRules.Mask(gemini_key)));

        public Task<string?> GetTelegramTokenAsync(CancellationToken cancellation_token = default) =>
            Task.FromResult<string?>(telegram_token);

        public Task<string?> GetGeminiKeyAsync(CancellationToken cancellation_token = default) =>
            Task.FromResult<string?>(gemini_key);

        public Task<Result> SaveTelegramTokenAsync(string token, CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> SaveGeminiKeyAsync(string key, CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> DeleteTelegramTokenAsync(CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> DeleteGeminiKeyAsync(CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());
    }

    private sealed class MemoryAccessStore(AssistantAccessSettings settings) : IAssistantAccessStore
    {
        private AssistantAccessSettings _settings = settings;

        public Task<AssistantAccessSettings> LoadAsync(CancellationToken cancellation_token = default) =>
            Task.FromResult(_settings);

        public Task<Result> SaveAsync(AssistantAccessSettings settings, CancellationToken cancellation_token = default)
        {
            _settings = settings;
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class RecordingAuditLog : IAssistantAuditLog
    {
        private readonly ConcurrentQueue<AssistantAuditEntry> _entries = new();

        public IReadOnlyList<AssistantAuditEntry> Entries => _entries.ToArray();

        public Task WriteAsync(AssistantAuditEntry entry, CancellationToken cancellation_token = default)
        {
            _entries.Enqueue(entry);
            return Task.CompletedTask;
        }
    }
}
