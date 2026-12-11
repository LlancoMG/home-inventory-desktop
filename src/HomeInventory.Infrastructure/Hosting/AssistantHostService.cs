using System.Diagnostics;
using System.IO;
using System.Net.Http;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using HomeInventory.Application.Notifications;
using HomeInventory.Infrastructure.Assistant;
using HomeInventory.Infrastructure.Gemini;
using HomeInventory.Infrastructure.Storage;
using HomeInventory.Infrastructure.Telegram;

namespace HomeInventory.Infrastructure.Hosting;

public enum AssistantHostState
{
    Stopped,
    Disabled,
    MissingCredentials,
    Running,
    /// <summary>Modo nube: el bot corre en el servidor, no en esta PC (T-15.03).</summary>
    Remote,
    Error
}

public sealed record AssistantHostStatus(AssistantHostState State, string Message)
{
    public static readonly AssistantHostStatus Stopped =
        new(AssistantHostState.Stopped, "Asistente detenido.");

    public bool IsRunning => State == AssistantHostState.Running;
}

/// <summary>
/// Hospeda el bot de Telegram dentro de la app de escritorio. Sin webhooks ni
/// puertos: solo long polling saliente y llamadas HTTPS puntuales a Gemini.
/// Arranca tras el login, se detiene al salir y se reinicia cuando Ajustes
/// cambia las credenciales, el modelo o la activación.
/// </summary>
public sealed class AssistantHostService : IAsyncDisposable
{
    public const int polling_timeout_seconds = 25;
    private static readonly TimeSpan polling_timeout =
        TimeSpan.FromSeconds(polling_timeout_seconds);
    private static readonly TimeSpan error_retry_delay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan stop_timeout = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan summary_check_interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan notification_check_interval = TimeSpan.FromSeconds(15);

    private readonly IInventoryStore _database;
    private readonly IAssistantSecretStore _secrets;
    private readonly AssistantAccessService _access;
    private readonly AssistantPairingService _pairing;
    private readonly AssistantRateLimiter _rate_limiter;
    private readonly IAssistantAuditLog _audit;
    private readonly IClock _clock;
    private readonly Func<string, ITelegramGateway>? _gateway_factory;
    private readonly Func<string, string, IAssistantModel>? _model_factory;
    private readonly Guid? _session_user_id;

    private readonly object _sync = new();

    private ITelegramGateway? _gateway;
    private IAssistantModel? _model;
    private AssistantMessageGuard? _guard;
    private AssistantQueryStore? _query_store;
    private AssistantConversationStore? _conversations;
    private AssistantItemActionStore? _action_store;
    private AssistantLoanStore? _loan_store;
    private AssistantLoanReturnStore? _loan_return_store;
    private HttpClient? _telegram_http;
    private HttpClient? _gemini_http;
    private CancellationTokenSource? _cancellation;
    private Task? _loop;
    private AssistantHostStatus _status = AssistantHostStatus.Stopped;
    private DateTimeOffset _next_summary_check = DateTimeOffset.MinValue;
    private DateTimeOffset _next_notification_check = DateTimeOffset.MinValue;

    public AssistantHostService(
        IInventoryStore database,
        IAssistantSecretStore secrets,
        AssistantAccessService access,
        AssistantPairingService pairing,
        AssistantRateLimiter rate_limiter,
        IAssistantAuditLog audit,
        IClock? clock = null,
        Func<string, ITelegramGateway>? gateway_factory = null,
        Func<string, string, IAssistantModel>? model_factory = null,
        Guid? session_user_id = null,
        bool runs_remotely = false)
    {
        RunsRemotely = runs_remotely;
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _access = access ?? throw new ArgumentNullException(nameof(access));
        _pairing = pairing ?? throw new ArgumentNullException(nameof(pairing));
        _rate_limiter = rate_limiter ?? throw new ArgumentNullException(nameof(rate_limiter));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _clock = clock ?? new SystemClock();
        _gateway_factory = gateway_factory;
        _model_factory = model_factory;
        _session_user_id = session_user_id;
    }

    public event EventHandler? StatusChanged;

    /// <summary>
    /// En modo nube la PC no hace long polling: Telegram admite un solo lector por
    /// bot y ese lector es el servidor. Ajustes sigue pudiendo probar credenciales.
    /// </summary>
    public bool RunsRemotely { get; }

    public AssistantHostStatus Status
    {
        get
        {
            lock (_sync)
            {
                return _status;
            }
        }
    }

    public async Task StartAsync(CancellationToken cancellation_token = default)
    {
        lock (_sync)
        {
            if (_loop is not null)
            {
                return;
            }
        }

        if (RunsRemotely)
        {
            SetStatus(
                AssistantHostState.Remote,
                "El asistente corre en el servidor de la nube, también con esta PC apagada.");
            return;
        }

        await _access.InitializeAsync(cancellation_token);
        if (!_access.IsEnabled)
        {
            SetStatus(
                AssistantHostState.Disabled,
                "El asistente está desactivado en Ajustes.");
            return;
        }

        var token = await _secrets.GetTelegramTokenAsync(cancellation_token);
        var gemini_key = await _secrets.GetGeminiKeyAsync(cancellation_token);
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(gemini_key))
        {
            SetStatus(
                AssistantHostState.MissingCredentials,
                "Falta el token de Telegram o la clave de Gemini en Ajustes.");
            return;
        }

        var gateway = CreateGateway(token);
        var model = CreateModel(gemini_key, _access.Model);
        var webhook = await gateway.DeleteWebhookAsync(cancellation_token);
        if (webhook.IsFailure)
        {
            DisposeOwnedClients();
            SetStatus(
                AssistantHostState.Error,
                webhook.Error!.Code == TelegramErrors.Unauthorized.Code
                    ? "Telegram rechazó el token. Revisá Ajustes."
                    : "No se pudo conectar con Telegram. Se reintentará al guardar Ajustes.");
            return;
        }

        var cancellation = new CancellationTokenSource();
        lock (_sync)
        {
            _gateway = gateway;
            _model = model;
            _query_store = new AssistantQueryStore();
            _conversations = new AssistantConversationStore();
            _action_store = new AssistantItemActionStore();
            _loan_store = new AssistantLoanStore();
            _loan_return_store = new AssistantLoanReturnStore();
            _guard = new AssistantMessageGuard(_access, _pairing, _rate_limiter);
            _cancellation = cancellation;
        }

        SetStatus(
            AssistantHostState.Running,
            "Asistente activo con long polling. Sin puertos abiertos.");

        lock (_sync)
        {
            _loop = Task.Run(() => PollLoopAsync(cancellation.Token));
        }
    }

    public async Task StopAsync(CancellationToken cancellation_token = default)
    {
        Task? loop;
        CancellationTokenSource? cancellation;
        lock (_sync)
        {
            loop = _loop;
            cancellation = _cancellation;
            _loop = null;
            _cancellation = null;
        }

        cancellation?.Cancel();
        if (loop is not null)
        {
            try
            {
                await loop.WaitAsync(stop_timeout, cancellation_token);
            }
            catch (TimeoutException)
            {
                // El long polling se cancela solo; no se bloquea el cierre de la app.
            }
            catch (OperationCanceledException)
            {
            }
        }

        cancellation?.Dispose();
        lock (_sync)
        {
            _gateway = null;
            _model = null;
            _guard = null;
            _query_store = null;
            _conversations = null;
            _action_store = null;
            _loan_store = null;
            _loan_return_store = null;
        }

        DisposeOwnedClients();
        SetStatus(AssistantHostState.Stopped, "Asistente detenido.");
    }

    public async Task RestartAsync(CancellationToken cancellation_token = default)
    {
        await StopAsync(cancellation_token);
        await StartAsync(cancellation_token);
    }

    /// <summary>
    /// Prueba las credenciales guardadas. Telegram se valida con
    /// <c>deleteWebhook</c> (idempotente, requisito del long polling) y Gemini con
    /// una interpretación mínima. No guarda ni muestra los secretos.
    /// </summary>
    public async Task<Result<string>> TestConnectionAsync(
        CancellationToken cancellation_token = default)
    {
        var token = await _secrets.GetTelegramTokenAsync(cancellation_token);
        var gemini_key = await _secrets.GetGeminiKeyAsync(cancellation_token);
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(gemini_key))
        {
            return Result<string>.Failure(AssistantErrors.MissingCredentials);
        }

        HttpClient? telegram_http = null;
        HttpClient? gemini_http = null;
        ITelegramGateway gateway;
        IAssistantModel model;
        if (_gateway_factory is not null)
        {
            gateway = _gateway_factory(token);
        }
        else
        {
            telegram_http = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(polling_timeout_seconds + 30)
            };
            gateway = new TelegramGateway(
                telegram_http,
                token,
                new JsonTelegramUpdateStore(
                    Path.Combine(_database.AssistantDirectory, JsonTelegramUpdateStore.file_name)));
        }

        if (_model_factory is not null)
        {
            model = _model_factory(gemini_key, _access.Model);
        }
        else
        {
            gemini_http = new HttpClient
            {
                BaseAddress = new Uri(GeminiAssistantModel.base_address),
                Timeout = TimeSpan.FromSeconds(60)
            };
            model = new GeminiAssistantModel(
                gemini_http,
                new GeminiAssistantModelOptions
                {
                    ApiKey = gemini_key,
                    Model = string.IsNullOrWhiteSpace(_access.Model)
                        ? GeminiAssistantModel.default_model
                        : _access.Model
                });
        }

        try
        {
            var telegram = await gateway.DeleteWebhookAsync(cancellation_token);
            if (telegram.IsFailure)
            {
                return Result<string>.Failure(telegram.Error!);
            }

            var probe = await model.InterpretAsync("ping", cancellation_token);
            if (probe.IsFailure)
            {
                return Result<string>.Failure(probe.Error!);
            }

            return Result<string>.Success(
                "Conexión con Telegram y Gemini correcta.");
        }
        finally
        {
            telegram_http?.Dispose();
            gemini_http?.Dispose();
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private async Task PollLoopAsync(CancellationToken cancellation_token)
    {
        while (!cancellation_token.IsCancellationRequested)
        {
            try
            {
                await SendNewNotificationsAsync(cancellation_token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception)
            {
                // Los avisos son opcionales: un error no debe frenar la atención de mensajes.
            }

            try
            {
                await SendDueSummariesAsync(cancellation_token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception)
            {
                // El resumen es opcional: un error no debe frenar la atención de mensajes.
            }

            Result<IReadOnlyList<AssistantInboundMessage>> updates;
            try
            {
                updates = await _gateway!.GetUpdatesAsync(
                    polling_timeout,
                    cancellation_token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception)
            {
                await DelayAsync(error_retry_delay, cancellation_token);
                continue;
            }

            if (updates.IsFailure)
            {
                if (updates.Error!.Code is "Telegram.Unauthorized" or "Telegram.Conflict")
                {
                    SetStatus(
                        AssistantHostState.Error,
                        updates.Error.Code == "Telegram.Conflict"
                            ? "Otra instancia está usando el mismo bot. Se detuvo el asistente."
                            : "Telegram rechazó el token. Revisá Ajustes.");
                    break;
                }

                await DelayAsync(error_retry_delay, cancellation_token);
                continue;
            }

            foreach (var message in updates.Value!)
            {
                if (cancellation_token.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    await HandleMessageAsync(message, cancellation_token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception)
                {
                    // Un mensaje defectuoso no debe detener el polling.
                }
            }
        }
    }

    /// <summary>
    /// Envía a cada chat autorizado un único mensaje con los avisos nuevos.
    /// <see cref="AssistantChatAccess.LastNotificationAtUtc"/> es el cursor: al
    /// arrancar manda una vez los pendientes y después solo lo que aparezca. Si
    /// el envío falla, no avanza el cursor y lo reintenta en la próxima revisión.
    /// </summary>
    private async Task SendNewNotificationsAsync(CancellationToken cancellation_token)
    {
        // Con horario (T-14.16) los avisos salen agrupados en sus turnos, no al instante.
        if (!_access.NotificationSchedule.IsInstant)
        {
            return;
        }

        var now = _clock.UtcNow;
        if (now < _next_notification_check)
        {
            return;
        }

        _next_notification_check = now.Add(notification_check_interval);
        var today = DateOnly.FromDateTime(now.ToLocalTime().DateTime);
        foreach (var chat in _access.Chats.ToArray())
        {
            var user_id = chat.LinkedUserId != Guid.Empty
                ? chat.LinkedUserId
                : _session_user_id.GetValueOrDefault();
            if (user_id == Guid.Empty)
            {
                continue;
            }

            await using var db_context = _database.CreateContext(user_id);
            var handler = new ListNotificationsHandler(
                db_context,
                new CurrentUser(user_id, _database.HouseholdId),
                _clock);
            var result = await handler.HandleAsync(
                new ListNotificationsQuery(Since: chat.LastNotificationAtUtc),
                cancellation_token);
            if (result.IsFailure)
            {
                continue;
            }

            var notifications = result.Value!;
            if (notifications.Count == 0)
            {
                if (chat.LastNotificationAtUtc is null)
                {
                    await _access.MarkNotificationsSentAsync(
                        chat.ChatId,
                        now,
                        cancellation_token);
                }

                continue;
            }

            var message = AssistantNotificationDigest.BuildMessage(notifications);
            if (message is null)
            {
                continue;
            }

            var delivered = true;
            foreach (var part in AssistantMessageChunker.Split(new AssistantReply(message)))
            {
                var sent = await _gateway!.SendMessageAsync(
                    chat.ChatId,
                    part,
                    cancellation_token);
                if (sent.IsFailure)
                {
                    delivered = false;
                    break;
                }
            }

            if (!delivered)
            {
                continue;
            }

            await _access.MarkNotificationsSentAsync(
                chat.ChatId,
                notifications.Max(notification => notification.CreatedAtUtc),
                cancellation_token);

            // El aviso inmediato ya mostró los pendientes: se evita que el
            // resumen de la mañana repita lo mismo el mismo día.
            if (chat.LastSummaryDate != today)
            {
                await _access.MarkSummarySentAsync(chat.ChatId, today, cancellation_token);
            }
        }
    }

    /// <summary>
    /// Envía el resumen diario a los chats que todavía no lo recibieron hoy. Se
    /// revisa como mucho una vez por minuto dentro del bucle de polling; si un
    /// envío falla, se reintenta en la próxima revisión.
    /// </summary>
    private async Task SendDueSummariesAsync(CancellationToken cancellation_token)
    {
        var now = _clock.UtcNow;
        if (now < _next_summary_check)
        {
            return;
        }

        _next_summary_check = now.Add(summary_check_interval);
        var schedule = _access.NotificationSchedule;
        if (schedule.IsOff)
        {
            return;
        }

        if (schedule.IsPeriodic)
        {
            await SendScheduledNotificationsAsync(schedule, now, cancellation_token);
            return;
        }

        var local_now = now.ToLocalTime().DateTime;
        var today = DateOnly.FromDateTime(local_now);
        foreach (var chat in _access.Chats.ToArray())
        {
            if (!AssistantDailySummary.IsDue(local_now, chat.LastSummaryDate, schedule.StartTime))
            {
                continue;
            }

            var message = await BuildSummaryAsync(chat, cancellation_token);
            if (message is not null)
            {
                var delivered = true;
                foreach (var part in AssistantMessageChunker.Split(new AssistantReply(message)))
                {
                    var sent = await _gateway!.SendMessageAsync(chat.ChatId, part, cancellation_token);
                    if (sent.IsFailure)
                    {
                        delivered = false;
                        break;
                    }
                }

                if (!delivered)
                {
                    continue;
                }
            }

            await _access.MarkSummarySentAsync(chat.ChatId, today, cancellation_token);
        }
    }

    /// <summary>
    /// Envío con horario (T-14.16): en cada turno manda a cada chat un solo mensaje
    /// con los avisos pendientes. Si no hay ninguno, el turno se da por cumplido sin
    /// mandar nada; si el envío falla, se reintenta en la próxima revisión.
    /// </summary>
    private async Task SendScheduledNotificationsAsync(
        AssistantNotificationSchedule schedule,
        DateTimeOffset now,
        CancellationToken cancellation_token)
    {
        var local_now = now.ToLocalTime().DateTime;
        if (schedule.LatestSlot(local_now) is not { } slot)
        {
            return;
        }

        foreach (var chat in _access.Chats.ToArray())
        {
            if (!schedule.IsSlotDue(local_now, chat.LastScheduledSendAt))
            {
                continue;
            }

            var user_id = chat.LinkedUserId != Guid.Empty
                ? chat.LinkedUserId
                : _session_user_id.GetValueOrDefault();
            if (user_id == Guid.Empty)
            {
                continue;
            }

            await using var db_context = _database.CreateContext(user_id);
            var result = await new ListNotificationsHandler(
                    db_context,
                    new CurrentUser(user_id, _database.HouseholdId),
                    _clock)
                .HandleAsync(new ListNotificationsQuery(), cancellation_token);
            if (result.IsFailure)
            {
                continue;
            }

            var notifications = result.Value!;
            if (AssistantNotificationDigest.BuildMessage(notifications, "Avisos pendientes") is { } message &&
                !await SendToChatAsync(chat.ChatId, message, cancellation_token))
            {
                continue;
            }

            await _access.MarkScheduledSendAsync(chat.ChatId, slot, cancellation_token);
            if (notifications.Count > 0)
            {
                // El cursor queda al día: si después se pasa a «al instante», no se repiten.
                await _access.MarkNotificationsSentAsync(
                    chat.ChatId,
                    notifications.Max(notification => notification.CreatedAtUtc),
                    cancellation_token);
            }
        }
    }

    private async Task<bool> SendToChatAsync(long chat_id, string message, CancellationToken cancellation_token)
    {
        foreach (var part in AssistantMessageChunker.Split(new AssistantReply(message)))
        {
            var sent = await _gateway!.SendMessageAsync(chat_id, part, cancellation_token);
            if (sent.IsFailure)
            {
                return false;
            }
        }

        return true;
    }

    private async Task<string?> BuildSummaryAsync(
        AssistantChatAccess chat,
        CancellationToken cancellation_token)
    {
        var user_id = chat.LinkedUserId != Guid.Empty
            ? chat.LinkedUserId
            : _session_user_id.GetValueOrDefault();
        await using var db_context = _database.CreateContext(user_id);
        var handler = new ListNotificationsHandler(
            db_context,
            new CurrentUser(user_id, _database.HouseholdId),
            _clock);
        var notifications = await handler.HandleAsync(
            new ListNotificationsQuery(),
            cancellation_token);
        if (notifications.IsFailure)
        {
            return null;
        }

        var included = notifications.Value!
            .Where(notification => AssistantDailySummary.IncludedTypes.Contains(notification.Type))
            .ToArray();
        return AssistantDailySummary.BuildMessage(included);
    }

    private async Task HandleMessageAsync(
        AssistantInboundMessage message,
        CancellationToken cancellation_token)
    {
        var started = Stopwatch.GetTimestamp();
        var action = message.HasCallback
            ? "callback"
            : message.HasPhoto
                ? "photo"
                : message.HasVoice
                    ? "voice"
                    : "message";

        AssistantGuardResult guard;
        try
        {
            guard = await _guard!.EvaluateAsync(
                message,
                _clock.UtcNow,
                cancellation_token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            await AuditAsync(message, null, action, "error", started, cancellation_token);
            return;
        }

        switch (guard.Outcome)
        {
            case AssistantGuardOutcome.Ignored:
                await AuditAsync(message, guard.Access, action, "ignored", started, cancellation_token);
                return;
            case AssistantGuardOutcome.Paired:
                await SendSafeAsync(message.ChatId, guard.Message, cancellation_token);
                await AuditAsync(message, guard.Access, "pairing", "paired", started, cancellation_token);
                return;
            case AssistantGuardOutcome.Rejected:
                await SendSafeAsync(message.ChatId, guard.Message, cancellation_token);
                await AuditAsync(message, guard.Access, action, "rejected", started, cancellation_token);
                return;
            case AssistantGuardOutcome.RateLimited:
                await SendSafeAsync(message.ChatId, guard.Message, cancellation_token);
                await AuditAsync(message, guard.Access, action, "rate_limited", started, cancellation_token);
                return;
        }

        if (message.HasCallback && !string.IsNullOrWhiteSpace(message.CallbackQueryId))
        {
            await _gateway!.AnswerCallbackQueryAsync(
                message.CallbackQueryId!,
                cancellation_token: cancellation_token);
        }

        var replies = await HandleOrchestratorAsync(
            message,
            guard.Access!,
            cancellation_token);
        if (replies is null)
        {
            await AuditAsync(message, guard.Access, action, "error", started, cancellation_token);
            return;
        }

        if (replies.IsFailure)
        {
            await SendSafeAsync(
                message.ChatId,
                "⚠️ No pude completar la operación. Revisá la configuración en Ajustes.",
                cancellation_token);
            await AuditAsync(message, guard.Access, action, "error", started, cancellation_token);
            return;
        }

        try
        {
            foreach (var reply in replies.Value!)
            {
                var sent = await _gateway!.SendMessageAsync(
                    message.ChatId,
                    reply,
                    cancellation_token);
                if (sent.IsFailure)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            await AuditAsync(message, guard.Access, action, "error", started, cancellation_token);
            return;
        }

        await AuditAsync(message, guard.Access, action, "ok", started, cancellation_token);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>?> HandleOrchestratorAsync(
        AssistantInboundMessage message,
        AssistantChatAccess access,
        CancellationToken cancellation_token)
    {
        try
        {
            return await BuildOrchestrator(access).HandleAsync(
                message,
                cancellation_token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            await SendSafeAsync(
                message.ChatId,
                "⚠️ No pude completar la operación. Revisá la configuración en Ajustes.",
                cancellation_token);
            return null;
        }
    }

    private AssistantOrchestrator BuildOrchestrator(AssistantChatAccess access)
    {
        var author_id = access.LinkedUserId != Guid.Empty
            ? access.LinkedUserId
            : _session_user_id.GetValueOrDefault();
        var inventory = new AssistantInventoryAdapter(
            _database,
            new CurrentUser(author_id, _database.HouseholdId),
            _clock);
        var query_handler = new AssistantQueryHandler(
            inventory,
            _model!,
            _clock,
            _query_store);
        var photo_handler = new AssistantPhotoLoadHandler(
            _gateway!,
            new SkiaAssistantPhotoSanitizer(),
            _model!,
            inventory,
            _clock,
            _conversations);
        var text_handler = new AssistantTextLoadHandler(
            inventory,
            _clock,
            _conversations);
        var meal_handler = new AssistantMealHandler(inventory, _model!, _clock);
        var action_handler = new AssistantItemActionHandler(
            inventory,
            _clock,
            _action_store);
        var voice_handler = new AssistantVoiceHandler(_gateway!, _model!);
        return new AssistantOrchestrator(
            query_handler,
            photo_handler,
            text_handler,
            meal_handler,
            action_handler,
            voice_handler,
            new AssistantExpiryHandler(inventory),
            new AssistantLoanHandler(inventory, _clock, _loan_store),
            new AssistantLoanReturnHandler(inventory, _clock, _loan_return_store));
    }

    private async Task SendSafeAsync(
        long chat_id,
        string? text,
        CancellationToken cancellation_token)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        try
        {
            await _gateway!.SendMessageAsync(
                chat_id,
                new AssistantReply(text),
                cancellation_token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            // Un mensaje informativo que no se puede enviar no detiene el bot.
        }
    }

    private async Task AuditAsync(
        AssistantInboundMessage message,
        AssistantChatAccess? access,
        string action,
        string result,
        long started,
        CancellationToken cancellation_token)
    {
        try
        {
            await _audit.WriteAsync(
                new AssistantAuditEntry(
                    _clock.UtcNow,
                    message.ChatId,
                    message.UserId,
                    access?.LinkedUserId,
                    action,
                    result,
                    (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds),
                cancellation_token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            // La auditoría nunca debe tumbar el asistente.
        }
    }

    private ITelegramGateway CreateGateway(string token) =>
        _gateway_factory is not null
            ? _gateway_factory(token)
            : CreateDefaultGateway(token);

    private IAssistantModel CreateModel(string gemini_key, string model) =>
        _model_factory is not null
            ? _model_factory(gemini_key, model)
            : CreateDefaultModel(gemini_key, model);

    private ITelegramGateway CreateDefaultGateway(string token)
    {
        _telegram_http ??= new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(polling_timeout_seconds + 30)
        };
        var store = new JsonTelegramUpdateStore(
            Path.Combine(_database.AssistantDirectory, JsonTelegramUpdateStore.file_name));
        return new TelegramGateway(_telegram_http, token, store);
    }

    private IAssistantModel CreateDefaultModel(string gemini_key, string model)
    {
        _gemini_http ??= new HttpClient
        {
            BaseAddress = new Uri(GeminiAssistantModel.base_address),
            Timeout = TimeSpan.FromSeconds(60)
        };
        return new GeminiAssistantModel(
            _gemini_http,
            new GeminiAssistantModelOptions
            {
                ApiKey = gemini_key,
                Model = string.IsNullOrWhiteSpace(model)
                    ? GeminiAssistantModel.default_model
                    : model
            });
    }

    private void DisposeOwnedClients()
    {
        _telegram_http?.Dispose();
        _telegram_http = null;
        _gemini_http?.Dispose();
        _gemini_http = null;
    }

    private void SetStatus(AssistantHostState state, string message)
    {
        lock (_sync)
        {
            _status = new AssistantHostStatus(state, message);
        }

        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private static async Task DelayAsync(
        TimeSpan delay,
        CancellationToken cancellation_token)
    {
        try
        {
            await Task.Delay(delay, cancellation_token);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
