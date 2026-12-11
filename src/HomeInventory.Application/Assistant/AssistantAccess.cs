using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Chat autorizado y cuenta del hogar a la que se vincula para la autoría.
/// El código de vinculación solo se guarda en memoria; esta lista es la que
/// persiste en el directorio de datos.
/// </summary>
public sealed record AssistantChatAccess(
    long ChatId,
    long UserId,
    string? DisplayName,
    Guid LinkedUserId,
    bool IsGroup,
    DateTimeOffset AddedAt)
{
    /// <summary>Día (hora local) en que se envió el último resumen diario a este chat.</summary>
    public DateOnly? LastSummaryDate { get; init; }

    /// <summary>
    /// Fecha UTC del aviso más nuevo ya enviado por Telegram. Se usa como
    /// cursor para no repetir avisos y para recuperar los pendientes al
    /// reiniciar la aplicación.
    /// </summary>
    public DateTimeOffset? LastNotificationAtUtc { get; init; }

    /// <summary>Último turno del horario de avisos ya enviado a este chat (hora local, T-14.16).</summary>
    public DateTime? LastScheduledSendAt { get; init; }
}

public sealed record AssistantAccessSettings(
    bool Enabled,
    bool AllowGroups,
    string Model,
    IReadOnlyList<AssistantChatAccess> Chats)
{
    public const string default_model = "gemini-3.5-flash-lite";
    public const int maximum_model_length = 100;

    public static AssistantAccessSettings Default =>
        new(false, false, default_model, []);

    /// <summary>Cuándo manda el bot los avisos (T-14.16). Si falta en un archivo viejo, rige el de siempre.</summary>
    public AssistantNotificationSchedule NotificationSchedule { get; init; } = AssistantNotificationSchedule.Default;
}

/// <summary>
/// Persistencia de la lista blanca y las preferencias no secretas. Nunca
/// contiene el token del bot ni la clave de Gemini.
/// </summary>
public interface IAssistantAccessStore
{
    Task<AssistantAccessSettings> LoadAsync(
        CancellationToken cancellation_token = default);

    Task<Result> SaveAsync(
        AssistantAccessSettings settings,
        CancellationToken cancellation_token = default);
}

/// <summary>
/// Almacén que comparten varios procesos (modo nube: la PC y el servidor). El
/// servicio relee antes de cada cambio para no pisar lo que guardó el otro.
/// </summary>
public interface ISharedAssistantAccessStore : IAssistantAccessStore;

/// <summary>
/// Estado en memoria de la lista blanca. Se carga al arrancar y se guarda en
/// cada cambio; el host consulta <see cref="Find"/> sin tocar el disco.
/// </summary>
public sealed class AssistantAccessService
{
    private readonly IAssistantAccessStore _store;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private AssistantAccessSettings _settings = AssistantAccessSettings.Default;
    private bool _initialized;

    public AssistantAccessService(IAssistantAccessStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public AssistantAccessSettings Snapshot => _settings;

    public bool IsEnabled => _settings.Enabled;

    public bool AllowGroups => _settings.AllowGroups;

    public string Model => _settings.Model;

    public IReadOnlyList<AssistantChatAccess> Chats => _settings.Chats;

    public async Task InitializeAsync(CancellationToken cancellation_token = default)
    {
        if (_initialized)
        {
            return;
        }

        await _gate.WaitAsync(cancellation_token);
        try
        {
            if (_initialized)
            {
                return;
            }

            _settings = Normalize(await _store.LoadAsync(cancellation_token));
            _initialized = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Vuelve a leer la lista guardada. En modo nube el servidor lo llama cada
    /// pocos segundos para ver los chats que se agregaron desde la PC.
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellation_token = default)
    {
        await _gate.WaitAsync(cancellation_token);
        try
        {
            _settings = Normalize(await _store.LoadAsync(cancellation_token));
            _initialized = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public AssistantChatAccess? Find(long chat_id) =>
        _settings.Chats.FirstOrDefault(chat => chat.ChatId == chat_id);

    public bool IsAuthorized(long chat_id, long user_id) =>
        Find(chat_id) is { } access && access.UserId == user_id;

    public async Task<Result> SetEnabledAsync(
        bool enabled,
        CancellationToken cancellation_token = default) =>
        await UpdateAsync(
            settings => settings with { Enabled = enabled },
            cancellation_token);

    public async Task<Result> SetAllowGroupsAsync(
        bool allow_groups,
        CancellationToken cancellation_token = default) =>
        await UpdateAsync(
            settings => settings with { AllowGroups = allow_groups },
            cancellation_token);

    public async Task<Result> SetModelAsync(
        string model,
        CancellationToken cancellation_token = default)
    {
        var trimmed = (model ?? string.Empty).Trim();
        if (trimmed.Length == 0 ||
            trimmed.Length > AssistantAccessSettings.maximum_model_length ||
            trimmed.Any(character =>
                !char.IsAsciiLetterOrDigit(character) &&
                character is not ('.' or '-' or '_')))
        {
            return Result.Failure(AssistantErrors.InvalidModelName);
        }

        return await UpdateAsync(
            settings => settings with { Model = trimmed },
            cancellation_token);
    }

    public async Task<Result> AuthorizeChatAsync(
        AssistantChatAccess access,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(access);
        if (access.ChatId == 0 ||
            access.UserId <= 0 ||
            access.LinkedUserId == Guid.Empty)
        {
            return Result.Failure(AssistantErrors.ChatNotAllowed);
        }

        return await UpdateAsync(
            settings =>
            {
                var chats = settings.Chats
                    .Where(chat => chat.ChatId != access.ChatId)
                    .Append(access)
                    .OrderBy(chat => chat.AddedAt)
                    .ToArray();
                return settings with { Chats = chats };
            },
            cancellation_token);
    }

    public async Task<Result> RevokeChatAsync(
        long chat_id,
        CancellationToken cancellation_token = default) =>
        await UpdateAsync(
            settings => settings with
            {
                Chats = settings.Chats
                    .Where(chat => chat.ChatId != chat_id)
                    .ToArray()
            },
            cancellation_token);

    public AssistantNotificationSchedule NotificationSchedule => _settings.NotificationSchedule;

    public async Task<Result> SetNotificationScheduleAsync(
        AssistantNotificationSchedule schedule,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (!Enum.IsDefined(schedule.Frequency))
        {
            return Result.Failure(AssistantErrors.InvalidNotificationSchedule);
        }

        return await UpdateAsync(
            settings => settings with { NotificationSchedule = AssistantNotificationSchedule.Normalize(schedule) },
            cancellation_token);
    }

    /// <summary>Registra el último turno del horario enviado a un chat.</summary>
    public async Task<Result> MarkScheduledSendAsync(
        long chat_id,
        DateTime slot_local,
        CancellationToken cancellation_token = default) =>
        await UpdateAsync(
            settings => settings with
            {
                Chats = settings.Chats
                    .Select(chat => chat.ChatId == chat_id
                        ? chat with { LastScheduledSendAt = slot_local }
                        : chat)
                    .ToArray()
            },
            cancellation_token);

    /// <summary>Registra el envío del resumen diario para no repetirlo el mismo día.</summary>
    public async Task<Result> MarkSummarySentAsync(
        long chat_id,
        DateOnly date,
        CancellationToken cancellation_token = default) =>
        await UpdateAsync(
            settings => settings with
            {
                Chats = settings.Chats
                    .Select(chat => chat.ChatId == chat_id
                        ? chat with { LastSummaryDate = date }
                        : chat)
                    .ToArray()
            },
            cancellation_token);

    /// <summary>
    /// Registra hasta qué aviso se envió por Telegram. Solo avanza el cursor:
    /// un envío viejo o fuera de orden no puede hacer retroceder el estado.
    /// </summary>
    public async Task<Result> MarkNotificationsSentAsync(
        long chat_id,
        DateTimeOffset sent_through,
        CancellationToken cancellation_token = default) =>
        await UpdateAsync(
            settings => settings with
            {
                Chats = settings.Chats
                    .Select(chat => chat.ChatId == chat_id
                        ? chat with
                        {
                            LastNotificationAtUtc =
                                chat.LastNotificationAtUtc is { } current &&
                                current > sent_through
                                    ? current
                                    : sent_through
                        }
                        : chat)
                    .ToArray()
            },
            cancellation_token);

    private async Task<Result> UpdateAsync(
        Func<AssistantAccessSettings, AssistantAccessSettings> update,
        CancellationToken cancellation_token)
    {
        await _gate.WaitAsync(cancellation_token);
        try
        {
            if (_store is ISharedAssistantAccessStore)
            {
                // Otro proceso (la PC o el servidor) pudo cambiarla: se parte de
                // lo guardado para no pisar sus cambios con una copia vieja.
                _settings = Normalize(await _store.LoadAsync(cancellation_token));
            }

            var updated = Normalize(update(_settings));
            var save = await _store.SaveAsync(updated, cancellation_token);
            if (save.IsSuccess)
            {
                _settings = updated;
            }

            return save;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static AssistantAccessSettings Normalize(AssistantAccessSettings settings)
    {
        var model = string.IsNullOrWhiteSpace(settings.Model)
            ? AssistantAccessSettings.default_model
            : settings.Model.Trim();
        var chats = settings.Chats
            .Where(chat =>
                chat.ChatId != 0 &&
                chat.UserId > 0 &&
                chat.LinkedUserId != Guid.Empty)
            .GroupBy(chat => chat.ChatId)
            .Select(group => group.OrderByDescending(chat => chat.AddedAt).First())
            .OrderBy(chat => chat.AddedAt)
            .ToArray();
        return new AssistantAccessSettings(
            settings.Enabled,
            settings.AllowGroups,
            model,
            chats)
        {
            NotificationSchedule = AssistantNotificationSchedule.Normalize(settings.NotificationSchedule)
        };
    }
}
