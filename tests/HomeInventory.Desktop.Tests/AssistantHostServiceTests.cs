using System.Collections.Concurrent;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Desktop.Services;
using HomeInventory.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class AssistantHostServiceTests
{
    private static readonly DateTimeOffset test_now =
        new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private static readonly Guid linked_user_id =
        Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task Start_WhenDisabled_ReportsDisabledWithoutConnecting()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var gateway_calls = 0;
        var host = CreateHost(
            context,
            enabled: false,
            gateway: new FakeGateway(),
            model: new FakeModel(),
            gateway_factory: _ =>
            {
                gateway_calls++;
                return new FakeGateway();
            });

        await host.StartAsync();

        Assert.Equal(AssistantHostState.Disabled, host.Status.State);
        Assert.Equal(0, gateway_calls);
    }

    [Fact]
    public async Task Start_WithoutCredentials_ReportsMissingCredentials()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var host = CreateHost(
            context,
            enabled: true,
            gateway: new FakeGateway(),
            model: new FakeModel(),
            telegram_token: null);

        await host.StartAsync();

        Assert.Equal(AssistantHostState.MissingCredentials, host.Status.State);
        Assert.Contains("Falta", host.Status.Message);
    }

    [Fact]
    public async Task Start_WhenTelegramRejectsToken_ReportsError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var gateway = new FakeGateway
        {
            DeleteWebhookResult = Result.Failure(TelegramErrors.Unauthorized)
        };
        var host = CreateHost(context, enabled: true, gateway: gateway, model: new FakeModel());

        await host.StartAsync();

        Assert.Equal(AssistantHostState.Error, host.Status.State);
        Assert.Contains("token", host.Status.Message);
    }

    [Fact]
    public async Task Running_AuthorizedHelpCommand_RepliesAndAudits()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var gateway = new FakeGateway();
        var audit = new RecordingAuditLog();
        var host = CreateHost(
            context,
            enabled: true,
            gateway: gateway,
            model: new FakeModel(),
            audit: audit,
            chats: [CreateChat(100, 200)]);

        await host.StartAsync();
        gateway.Enqueue(CreateMessage(1, 100, 200, "/ayuda"));
        await WaitUntilAsync(() => gateway.Sent.Count > 0);

        Assert.Equal(AssistantHostState.Running, host.Status.State);
        var (chat_id, reply) = Assert.Single(gateway.Sent);
        Assert.Equal(100, chat_id);
        Assert.Contains("¿Qué puedo hacer por vos?", reply.Text);
        await WaitUntilAsync(() => audit.Entries.Count > 0);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal("message", entry.Action);
        Assert.Equal("ok", entry.Result);
        Assert.Equal(linked_user_id, entry.LinkedUserId);

        await host.StopAsync();

        Assert.Equal(AssistantHostState.Stopped, host.Status.State);
    }

    [Fact]
    public async Task Running_PairingCode_AuthorizesChatAndConfirms()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var gateway = new FakeGateway();
        var access_store = new FakeAccessStore
        {
            Settings = new AssistantAccessSettings(
                true,
                false,
                AssistantAccessSettings.default_model,
                [])
        };
        var pairing = new AssistantPairingService();
        var host = CreateHost(
            context,
            enabled: true,
            gateway: gateway,
            model: new FakeModel(),
            access_store: access_store,
            pairing: pairing);

        await host.StartAsync();
        var code = pairing.GenerateCode(linked_user_id, test_now);
        gateway.Enqueue(CreateMessage(1, 100, 200, "/vincular " + code));
        await WaitUntilAsync(() => gateway.Sent.Count > 0);

        var (_, reply) = Assert.Single(gateway.Sent);
        Assert.Contains("vinculado", reply.Text);
        Assert.NotNull(access_store.Settings.Chats.SingleOrDefault(chat => chat.ChatId == 100));

        await host.StopAsync();
    }

    [Fact]
    public async Task Running_RateLimitedUser_GetsLimitAndAudit()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var gateway = new FakeGateway();
        var audit = new RecordingAuditLog();
        var limiter = new AssistantRateLimiter();
        for (var index = 0; index < AssistantRateLimiter.messages_per_minute; index++)
        {
            limiter.Check(200, false, test_now);
        }

        var host = CreateHost(
            context,
            enabled: true,
            gateway: gateway,
            model: new FakeModel(),
            audit: audit,
            rate_limiter: limiter,
            chats: [CreateChat(100, 200)]);

        await host.StartAsync();
        gateway.Enqueue(CreateMessage(1, 100, 200, "/ayuda"));
        await WaitUntilAsync(() => gateway.Sent.Count > 0);

        var (_, reply) = Assert.Single(gateway.Sent);
        Assert.Contains("demasiados mensajes", reply.Text);
        await WaitUntilAsync(() => audit.Entries.Count > 0);
        Assert.Equal("rate_limited", Assert.Single(audit.Entries).Result);

        await host.StopAsync();
    }

    [Fact]
    public async Task Running_CallbackQuery_IsAcknowledged()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var gateway = new FakeGateway();
        var host = CreateHost(
            context,
            enabled: true,
            gateway: gateway,
            model: new FakeModel(),
            chats: [CreateChat(100, 200)]);

        await host.StartAsync();
        gateway.Enqueue(CreateMessage(
            1,
            100,
            200,
            text: null,
            callback_data: "match:desconocido",
            callback_query_id: "cb-1"));
        await WaitUntilAsync(() => gateway.AnsweredCallbacks.Count > 0);

        Assert.Contains("cb-1", gateway.AnsweredCallbacks);

        await host.StopAsync();
    }

    [Fact]
    public async Task TestConnection_ReportsSuccessOrInvalidKey()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var gateway = new FakeGateway();
        var model = new FakeModel();
        var host = CreateHost(context, enabled: true, gateway: gateway, model: model);

        var success = await host.TestConnectionAsync();
        model.InterpretResult = Result<AssistantInterpretation>.Failure(
            AssistantModelErrors.Unauthorized);
        var invalid_key = await host.TestConnectionAsync();
        model.InterpretResult = Result<AssistantInterpretation>.Failure(
            AssistantModelErrors.ModelNotFound);
        var missing_model = await host.TestConnectionAsync();

        Assert.True(success.IsSuccess);
        Assert.True(invalid_key.IsFailure);
        Assert.Equal("AssistantModel.Unauthorized", invalid_key.Error!.Code);
        Assert.True(missing_model.IsFailure);
        Assert.Equal("AssistantModel.ModelNotFound", missing_model.Error!.Code);
    }

    [Fact]
    public async Task TestConnection_WithoutCredentials_ReturnsMissingError()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var host = CreateHost(
            context,
            enabled: true,
            gateway: new FakeGateway(),
            model: new FakeModel(),
            telegram_token: null);

        var result = await host.TestConnectionAsync();

        Assert.True(result.IsFailure);
        Assert.Equal("Assistant.MissingCredentials", result.Error!.Code);
    }

    [Fact]
    public async Task Stop_WhenNeverStarted_IsIdempotent()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        var host = CreateHost(context, enabled: true, gateway: new FakeGateway(), model: new FakeModel());

        await host.StopAsync();
        await host.StopAsync();

        Assert.Equal(AssistantHostState.Stopped, host.Status.State);
    }

    [Fact]
    public async Task Running_DailySummaryDue_SendsPendingAlertsOncePerDay()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync(
            "Vence pronto: Leche",
            "Vence el 08/12/2026 · Casa > Cocina > Heladera",
            NotificationType.ExpiryApproaching);
        await context.CreateNotificationAsync(
            "Stock bajo: Arroz",
            "Quedan 1 kg (mínimo 2 kg) · Casa > Cocina > Alacena");
        await context.CreateNotificationAsync(
            "Garantía por vencer: Taladro",
            "La garantía vence el 20/12/2026.",
            NotificationType.WarrantyExpiring);
        var gateway = new FakeGateway();
        var access_store = new FakeAccessStore();
        // Los avisos ya llegaron al chat por el envío inmediato (T-14.14); si no,
        // ese envío sale primero y omite el resumen del día (ver la prueba siguiente).
        var host = CreateHost(
            context,
            enabled: true,
            gateway: gateway,
            model: new FakeModel(),
            access_store: access_store,
            chats: [CreateChat(100, 200) with { LastNotificationAtUtc = await LatestNotificationAtAsync(context) }]);
        var local_now = test_now.ToLocalTime().DateTime;
        var expected_due = AssistantDailySummary.IsDue(local_now, null);

        await host.StartAsync();
        await WaitUntilAsync(() => access_store.Settings.Chats.Single().LastSummaryDate is not null || !expected_due);
        gateway.Enqueue(CreateMessage(1, 100, 200, "/ayuda"));
        await WaitUntilAsync(() => gateway.Sent.Any(sent => sent.Reply.Text.Contains("¿Qué puedo hacer por vos?")));
        await host.StopAsync();

        var summaries = gateway.Sent
            .Where(sent => sent.Reply.Text.Contains("Resumen del día"))
            .ToArray();
        if (!expected_due)
        {
            Assert.Empty(summaries);
            return;
        }

        var (chat_id, reply) = Assert.Single(summaries);
        Assert.Equal(100, chat_id);
        Assert.Contains("<b>Leche</b>", reply.Text);
        Assert.Contains("<b>Arroz</b>", reply.Text);
        Assert.DoesNotContain("Taladro", reply.Text);
        Assert.Empty(reply.Buttons);
        Assert.Equal(
            DateOnly.FromDateTime(local_now),
            access_store.Settings.Chats.Single().LastSummaryDate);
    }

    [Fact]
    public async Task Running_PendingAlertsAtStart_SendsDigestAndSkipsTodaysSummary()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync(
            "Vence pronto: Leche",
            "Vence el 08/12/2026 · Casa > Cocina > Heladera",
            NotificationType.ExpiryApproaching);
        var gateway = new FakeGateway();
        var access_store = new FakeAccessStore();
        var host = CreateHost(
            context,
            enabled: true,
            gateway: gateway,
            model: new FakeModel(),
            access_store: access_store,
            chats: [CreateChat(100, 200)]);
        var today = DateOnly.FromDateTime(test_now.ToLocalTime().DateTime);

        await host.StartAsync();
        await WaitUntilAsync(() => access_store.Settings.Chats.Single().LastNotificationAtUtc is not null);
        gateway.Enqueue(CreateMessage(1, 100, 200, "/ayuda"));
        await WaitUntilAsync(() => gateway.Sent.Any(sent => sent.Reply.Text.Contains("¿Qué puedo hacer por vos?")));
        await host.StopAsync();

        var digest = Assert.Single(gateway.Sent, sent => sent.Reply.Text.Contains("Avisos nuevos"));
        Assert.Contains("<b>Leche</b>", digest.Reply.Text);
        Assert.DoesNotContain(gateway.Sent, sent => sent.Reply.Text.Contains("Resumen del día"));
        Assert.Equal(today, access_store.Settings.Chats.Single().LastSummaryDate);
    }

    [Fact]
    public async Task Running_NewNotifications_SendsOneDigestMessage()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync(
            "Stock bajo: Arroz",
            "Quedan 1 kg (mínimo 2 kg) · Casa > Cocina > Alacena");
        await context.CreateNotificationAsync(
            "Préstamo vencido: Juan — Silla",
            "Venció el 01/12/2026 · Casa > Comedor",
            NotificationType.LoanOverdue);
        var gateway = new FakeGateway();
        var access_store = new FakeAccessStore();
        var host = CreateHost(
            context,
            enabled: true,
            gateway: gateway,
            model: new FakeModel(),
            access_store: access_store,
            chats: [CreateChat(100, 200)]);

        await host.StartAsync();
        await WaitUntilAsync(() => gateway.Sent.Any(
            sent => sent.Reply.Text.Contains("Avisos nuevos")));

        var digest = Assert.Single(
            gateway.Sent,
            sent => sent.Reply.Text.Contains("Avisos nuevos"));
        Assert.Equal(100, digest.ChatId);
        Assert.Contains("Stock bajo (1)", digest.Reply.Text);
        Assert.Contains("<b>Arroz</b>", digest.Reply.Text);
        Assert.Contains("Préstamos vencidos (1)", digest.Reply.Text);
        Assert.Contains("<b>Juan — Silla</b>", digest.Reply.Text);
        Assert.NotNull(access_store.Settings.Chats.Single().LastNotificationAtUtc);

        await host.StopAsync();
    }

    [Fact]
    public async Task Running_PeriodicSchedule_SendsPendingAlertsOncePerSlot()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync(
            "Vence pronto: Leche",
            "Vence el 08/12/2026 · Casa > Cocina > Heladera",
            NotificationType.ExpiryApproaching);
        var gateway = new FakeGateway();
        // Cada hora desde las 0:00: siempre hay un turno vencido al arrancar (T-14.16).
        var schedule = new AssistantNotificationSchedule(AssistantNotificationFrequency.EveryHour, new TimeOnly(0, 0));
        var access_store = new FakeAccessStore
        {
            Settings = new AssistantAccessSettings(true, false, AssistantAccessSettings.default_model, [CreateChat(100, 200)])
            {
                NotificationSchedule = schedule
            }
        };
        var host = CreateHost(context, enabled: true, gateway: gateway, model: new FakeModel(), access_store: access_store);
        var expected_slot = schedule.LatestSlot(test_now.ToLocalTime().DateTime);

        await host.StartAsync();
        await WaitUntilAsync(() => access_store.Settings.Chats.Single().LastScheduledSendAt is not null);
        gateway.Enqueue(CreateMessage(1, 100, 200, "/ayuda"));
        await WaitUntilAsync(() => gateway.Sent.Any(sent => sent.Reply.Text.Contains("¿Qué puedo hacer por vos?")));
        await host.StopAsync();

        var pending = Assert.Single(gateway.Sent, sent => sent.Reply.Text.Contains("Avisos pendientes"));
        Assert.Contains("<b>Leche</b>", pending.Reply.Text);
        Assert.DoesNotContain(gateway.Sent, sent => sent.Reply.Text.Contains("Avisos nuevos"));
        Assert.DoesNotContain(gateway.Sent, sent => sent.Reply.Text.Contains("Resumen del día"));
        var chat = access_store.Settings.Chats.Single();
        Assert.Equal(expected_slot, chat.LastScheduledSendAt);
        Assert.NotNull(chat.LastNotificationAtUtc);
    }

    [Fact]
    public async Task Running_NotificationsOff_SendsNoAlerts()
    {
        await using var context = await DesktopTestContext.CreateAsync();
        await context.CreateNotificationAsync(
            "Vence pronto: Leche",
            "Vence el 08/12/2026 · Casa > Cocina > Heladera",
            NotificationType.ExpiryApproaching);
        var gateway = new FakeGateway();
        var access_store = new FakeAccessStore
        {
            Settings = new AssistantAccessSettings(true, false, AssistantAccessSettings.default_model, [CreateChat(100, 200)])
            {
                NotificationSchedule = new(AssistantNotificationFrequency.Off, new TimeOnly(0, 0))
            }
        };
        var host = CreateHost(context, enabled: true, gateway: gateway, model: new FakeModel(), access_store: access_store);

        await host.StartAsync();
        gateway.Enqueue(CreateMessage(1, 100, 200, "/ayuda"));
        await WaitUntilAsync(() => gateway.Sent.Any(sent => sent.Reply.Text.Contains("¿Qué puedo hacer por vos?")));
        await host.StopAsync();

        Assert.Single(gateway.Sent);
        Assert.Null(access_store.Settings.Chats.Single().LastNotificationAtUtc);
    }

    private static AssistantHostService CreateHost(
        DesktopTestContext context,
        bool enabled,
        FakeGateway gateway,
        FakeModel model,
        RecordingAuditLog? audit = null,
        FakeAccessStore? access_store = null,
        AssistantPairingService? pairing = null,
        AssistantRateLimiter? rate_limiter = null,
        IReadOnlyList<AssistantChatAccess>? chats = null,
        string? telegram_token = "123456789:ABCDEFGHIJKLMNOPQRSTUVWXYZ",
        Func<string, ITelegramGateway>? gateway_factory = null)
    {
        var store = access_store ?? new FakeAccessStore();
        if (access_store is null || chats is not null)
        {
            store.Settings = new AssistantAccessSettings(
                enabled,
                false,
                AssistantAccessSettings.default_model,
                chats ?? []);
        }

        var access = new AssistantAccessService(store);
        var secrets = new FakeSecretStore
        {
            TelegramToken = telegram_token,
            GeminiKey = "AIzaSyA1234567890"
        };
        return new AssistantHostService(
            context.Database,
            secrets,
            access,
            pairing ?? new AssistantPairingService(),
            rate_limiter ?? new AssistantRateLimiter(),
            audit ?? new RecordingAuditLog(),
            new FixedClock(),
            gateway_factory ?? (_ => gateway),
            (_, _) => model);
    }

    private static AssistantInboundMessage CreateMessage(
        long update_id,
        long chat_id,
        long user_id,
        string? text,
        string? callback_data = null,
        string? callback_query_id = null) =>
        new(
            update_id,
            chat_id,
            user_id,
            Text: text,
            CallbackData: callback_data,
            UserName: "Usuario",
            CallbackQueryId: callback_query_id);

    // Fecha del aviso más nuevo: como cursor deja los avisos existentes como ya enviados.
    private static async Task<DateTimeOffset> LatestNotificationAtAsync(DesktopTestContext context)
    {
        await using var db_context = context.Database.CreateContext();
        var created_dates = await db_context.Notifications
            .Select(notification => notification.CreatedAtUtc)
            .ToListAsync();
        return created_dates.Max();
    }

    private static AssistantChatAccess CreateChat(long chat_id, long user_id) =>
        new(
            chat_id,
            user_id,
            "Usuario",
            linked_user_id,
            chat_id < 0,
            test_now);

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        int timeout_milliseconds = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeout_milliseconds);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("La condición no se cumplió a tiempo.");
            }

            await Task.Delay(25);
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => test_now;
    }

    private sealed class FakeSecretStore : IAssistantSecretStore
    {
        public string? TelegramToken { get; set; }

        public string? GeminiKey { get; set; }

        public Task<AssistantSecretStatus> GetStatusAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(new AssistantSecretStatus(
                TelegramToken is not null,
                GeminiKey is not null,
                TelegramToken is null ? null : AssistantSecretRules.Mask(TelegramToken),
                GeminiKey is null ? null : AssistantSecretRules.Mask(GeminiKey)));

        public Task<string?> GetTelegramTokenAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(TelegramToken);

        public Task<string?> GetGeminiKeyAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(GeminiKey);

        public Task<Result> SaveTelegramTokenAsync(
            string token,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> SaveGeminiKeyAsync(
            string key,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> DeleteTelegramTokenAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> DeleteGeminiKeyAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Result.Success());
    }

    private sealed class FakeAccessStore : IAssistantAccessStore
    {
        public AssistantAccessSettings Settings { get; set; } =
            AssistantAccessSettings.Default;

        public Task<AssistantAccessSettings> LoadAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(Settings);

        public Task<Result> SaveAsync(
            AssistantAccessSettings settings,
            CancellationToken cancellation_token = default)
        {
            Settings = settings;
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class RecordingAuditLog : IAssistantAuditLog
    {
        private readonly ConcurrentQueue<AssistantAuditEntry> _entries = new();

        public IReadOnlyList<AssistantAuditEntry> Entries => _entries.ToArray();

        public Task WriteAsync(
            AssistantAuditEntry entry,
            CancellationToken cancellation_token = default)
        {
            _entries.Enqueue(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeGateway : ITelegramGateway
    {
        private readonly SemaphoreSlim _signal = new(0);
        private readonly ConcurrentQueue<IReadOnlyList<AssistantInboundMessage>> _batches = new();

        public Result DeleteWebhookResult { get; set; } = Result.Success();

        public ConcurrentQueue<(long ChatId, AssistantReply Reply)> Sent { get; } = new();

        public ConcurrentQueue<string> AnsweredCallbacks { get; } = new();

        public void Enqueue(params AssistantInboundMessage[] messages)
        {
            _batches.Enqueue(messages);
            _signal.Release();
        }

        public Task<Result> DeleteWebhookAsync(
            CancellationToken cancellation_token = default) =>
            Task.FromResult(DeleteWebhookResult);

        public async Task<Result<IReadOnlyList<AssistantInboundMessage>>> GetUpdatesAsync(
            TimeSpan timeout,
            CancellationToken cancellation_token = default)
        {
            await _signal.WaitAsync(cancellation_token);
            var updates = _batches.TryDequeue(out var batch)
                ? batch
                : (IReadOnlyList<AssistantInboundMessage>)[];
            return Result<IReadOnlyList<AssistantInboundMessage>>.Success(updates);
        }

        public Task<Result> SendMessageAsync(
            long chat_id,
            AssistantReply reply,
            CancellationToken cancellation_token = default)
        {
            Sent.Enqueue((chat_id, reply));
            return Task.FromResult(Result.Success());
        }

        public Task<Result> AnswerCallbackQueryAsync(
            string callback_query_id,
            string? text = null,
            CancellationToken cancellation_token = default)
        {
            AnsweredCallbacks.Enqueue(callback_query_id);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<AssistantPhotoContent>> DownloadPhotoAsync(
            string file_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(
                Result<AssistantPhotoContent>.Failure(TelegramErrors.FileNotFound));

        public Task<Result<AssistantAudioContent>> DownloadVoiceAsync(
            string file_id,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(
                Result<AssistantAudioContent>.Failure(TelegramErrors.FileNotFound));
    }

    private sealed class FakeModel : IAssistantModel
    {
        public Result<AssistantInterpretation> InterpretResult { get; set; } =
            Result<AssistantInterpretation>.Success(
                new AssistantInterpretation(AssistantIntent.Unknown, "ping"));

        public Task<Result<AssistantInterpretation>> InterpretAsync(
            string text,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(InterpretResult);

        public Task<Result<AssistantPhotoAnalysis>> AnalyzePhotoAsync(
            AssistantPhotoContent photo,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(
                Result<AssistantPhotoAnalysis>.Failure(AssistantModelErrors.Blocked));

        public Task<Result<AssistantMealSuggestions>> SuggestMealsAsync(
            IReadOnlyList<AssistantFoodItem> items,
            AssistantMealOptions? options = null,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(
                Result<AssistantMealSuggestions>.Failure(AssistantModelErrors.Blocked));

        public Task<Result<string>> TranscribeAudioAsync(
            AssistantAudioContent audio,
            CancellationToken cancellation_token = default) =>
            Task.FromResult(
                Result<string>.Failure(AssistantModelErrors.Blocked));
    }
}
