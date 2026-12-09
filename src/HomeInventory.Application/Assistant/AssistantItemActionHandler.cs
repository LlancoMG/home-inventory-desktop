using System.Globalization;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

public enum AssistantItemActionKind
{
    Delete,
    Move
}

public enum AssistantItemActionStep
{
    ChooseItem,
    ChooseDestination,
    Confirm
}

public sealed record AssistantPendingItemAction(
    string Token,
    AssistantItemActionKind Kind,
    AssistantItemActionStep Step,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<AssistantItemMatch> ItemOptions,
    AssistantItemMatch? Item = null,
    string? DestinationQuery = null,
    IReadOnlyList<AssistantDestination> DestinationOptions = null!,
    AssistantDestination? Destination = null)
{
    public IReadOnlyList<AssistantDestination> DestinationOptionsSafe =>
        DestinationOptions ?? [];

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;
}

public sealed class AssistantItemActionStore
{
    private readonly object _sync = new();
    private readonly Dictionary<long, AssistantPendingItemAction> _pending = new();

    public bool TryGet(
        long chat_id,
        DateTimeOffset now,
        out AssistantPendingItemAction? pending)
    {
        lock (_sync)
        {
            if (!_pending.TryGetValue(chat_id, out var stored))
            {
                pending = null;
                return false;
            }

            if (stored.IsExpired(now))
            {
                _pending.Remove(chat_id);
                pending = null;
                return false;
            }

            pending = stored;
            return true;
        }
    }

    public void Set(long chat_id, AssistantPendingItemAction pending)
    {
        lock (_sync)
        {
            _pending[chat_id] = pending;
        }
    }

    public void Remove(long chat_id)
    {
        lock (_sync)
        {
            _pending.Remove(chat_id);
        }
    }
}

/// <summary>
/// Elimina o mueve artículos desde el chat. Siempre busca primero, muestra qué
/// va a pasar y exige una confirmación con botones. Los tokens viven en memoria,
/// vencen a los diez minutos y se consumen una sola vez.
/// </summary>
public sealed class AssistantItemActionHandler
{
    public const int maximum_item_matches = 5;
    public const int maximum_destination_matches = 5;

    public const string item_pick_prefix = "apk:";
    public const string destination_pick_prefix = "adp:";
    public const string destination_other_prefix = "ado:";
    public const string confirm_delete_prefix = "adl:";
    public const string confirm_move_prefix = "amv:";
    public const string cancel_prefix = "acn:";

    public static readonly TimeSpan pending_lifetime = TimeSpan.FromMinutes(10);

    private readonly IAssistantInventory _inventory;
    private readonly IClock _clock;
    private readonly AssistantItemActionStore _store;

    public AssistantItemActionHandler(
        IAssistantInventory inventory,
        IClock clock,
        AssistantItemActionStore? store = null)
    {
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _store = store ?? new AssistantItemActionStore();
    }

    public bool HasPendingOperation(long chat_id) =>
        _store.TryGet(chat_id, _clock.UtcNow, out _);

    public bool Cancel(long chat_id)
    {
        if (!_store.TryGet(chat_id, _clock.UtcNow, out _))
        {
            return false;
        }

        _store.Remove(chat_id);
        return true;
    }

    public static bool IsActionCallback(string? callback_data)
    {
        if (string.IsNullOrWhiteSpace(callback_data))
        {
            return false;
        }

        return callback_data.StartsWith(item_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(destination_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(destination_other_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(confirm_delete_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(confirm_move_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(cancel_prefix, StringComparison.Ordinal);
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> StartDeleteAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token = default)
    {
        if (_store.TryGet(chat_id, _clock.UtcNow, out _))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.OperationInProgress);
        }

        var query = ParseDeleteQuery(text);
        if (query.Length == 0)
        {
            return Reply(AssistantText.Warning(AssistantErrors.ItemQueryRequired.Message));
        }

        var search = await _inventory.SearchAsync(query, cancellation_token);
        if (search.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(search.Error!);
        }

        var matches = search.Value!;
        if (matches.Count == 0)
        {
            return Reply(BuildNotFoundReply(query));
        }

        if (matches.Count == 1)
        {
            var pending = NewPending(
                chat_id,
                AssistantItemActionKind.Delete,
                AssistantItemActionStep.Confirm,
                item: matches[0]);
            return Reply(BuildDeleteConfirmation(pending));
        }

        var options = matches.Take(maximum_item_matches).ToArray();
        var selecting = NewPending(
            chat_id,
            AssistantItemActionKind.Delete,
            AssistantItemActionStep.ChooseItem,
            item_options: options);
        return Reply(BuildItemSelection(selecting, query));
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> StartMoveAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token = default)
    {
        if (_store.TryGet(chat_id, _clock.UtcNow, out _))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.OperationInProgress);
        }

        var request = ParseMoveRequest(text);
        if (request is null || request.ItemQuery.Length == 0)
        {
            return Reply(AssistantText.Warning(AssistantErrors.ItemQueryRequired.Message));
        }

        var search = await _inventory.SearchAsync(
            request.ItemQuery,
            cancellation_token);
        if (search.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(search.Error!);
        }

        var matches = search.Value!;
        if (matches.Count == 0)
        {
            return Reply(BuildNotFoundReply(request.ItemQuery));
        }

        if (matches.Count > 1)
        {
            var options = matches.Take(maximum_item_matches).ToArray();
            var selecting = NewPending(
                chat_id,
                AssistantItemActionKind.Move,
                AssistantItemActionStep.ChooseItem,
                item_options: options,
                destination_query: request.DestinationQuery);
            return Reply(BuildItemSelection(selecting, request.ItemQuery));
        }

        var pending = NewPending(
            chat_id,
            AssistantItemActionKind.Move,
            AssistantItemActionStep.ChooseDestination,
            item: matches[0],
            destination_query: request.DestinationQuery);
        return await ContinueMoveAsync(chat_id, pending, cancellation_token);
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> HandlePendingTextAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token = default)
    {
        if (!_store.TryGet(chat_id, _clock.UtcNow, out var pending) || pending is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NothingPending);
        }

        if (pending.Step == AssistantItemActionStep.ChooseItem)
        {
            return Reply(AssistantText.Warning("Elegí el artículo con los botones del mensaje anterior o enviá /cancelar."));
        }

        if (pending.Kind == AssistantItemActionKind.Move
            && pending.Step == AssistantItemActionStep.ChooseDestination)
        {
            var query = (text ?? string.Empty).Trim();
            if (query.Length == 0)
            {
                return Reply(AssistantText.Question("¿A qué espacio lo muevo?") + "\n" +
                    AssistantText.Hint(AssistantText.cancel_hint));
            }

            var updated = pending with { DestinationQuery = query };
            _store.Set(chat_id, updated);
            return await ResolveDestinationAsync(
                chat_id,
                updated,
                query,
                cancellation_token);
        }

        return Reply(AssistantText.Warning("Usá los botones del mensaje anterior o enviá /cancelar."));
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> HandleCallbackAsync(
        long chat_id,
        string callback_data,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(callback_data))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.InvalidToken);
        }

        if (TryParseTokenCallback(callback_data, cancel_prefix, out var cancel_token))
        {
            if (!_store.TryGet(chat_id, _clock.UtcNow, out var pending)
                || pending is null
                || !string.Equals(cancel_token, pending.Token, StringComparison.Ordinal))
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(
                    AssistantErrors.InvalidToken);
            }

            _store.Remove(chat_id);
            return Reply(AssistantText.Cancelled("No se eliminó ni movió nada."));
        }

        if (!_store.TryGet(chat_id, _clock.UtcNow, out var current)
            || current is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.InvalidToken);
        }

        if (TryParseIndexedCallback(
            callback_data,
            item_pick_prefix,
            out var item_token,
            out var item_index))
        {
            if (!string.Equals(item_token, current.Token, StringComparison.Ordinal)
                || current.Step != AssistantItemActionStep.ChooseItem
                || item_index < 0
                || item_index >= current.ItemOptions.Count)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(
                    AssistantErrors.InvalidToken);
            }

            var selected = current with
            {
                Step = current.Kind == AssistantItemActionKind.Delete
                    ? AssistantItemActionStep.Confirm
                    : AssistantItemActionStep.ChooseDestination,
                Item = current.ItemOptions[item_index]
            };
            _store.Set(chat_id, selected);
            if (selected.Kind == AssistantItemActionKind.Delete)
            {
                return Reply(BuildDeleteConfirmation(selected));
            }

            return await ContinueMoveAsync(chat_id, selected, cancellation_token);
        }

        if (TryParseIndexedCallback(
            callback_data,
            destination_pick_prefix,
            out var destination_token,
            out var destination_index))
        {
            if (!string.Equals(destination_token, current.Token, StringComparison.Ordinal)
                || current.Step != AssistantItemActionStep.ChooseDestination
                || destination_index < 0
                || destination_index >= current.DestinationOptionsSafe.Count)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(
                    AssistantErrors.InvalidToken);
            }

            var confirmed = current with
            {
                Step = AssistantItemActionStep.Confirm,
                Destination = current.DestinationOptionsSafe[destination_index]
            };
            _store.Set(chat_id, confirmed);
            return Reply(BuildMoveConfirmation(confirmed));
        }

        if (TryParseTokenCallback(
            callback_data,
            destination_other_prefix,
            out var other_token))
        {
            if (!string.Equals(other_token, current.Token, StringComparison.Ordinal)
                || current.Step != AssistantItemActionStep.ChooseDestination)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(
                    AssistantErrors.InvalidToken);
            }

            return Reply(new AssistantReply(
                AssistantText.Question("¿Cómo se llama el espacio?") + "\n" +
                AssistantText.Hint("Escribilo, por ejemplo: Heladera, Alacena o Estante 2."))
            {
                Buttons = [AssistantText.Action(AssistantText.cancel_label, cancel_prefix + current.Token)]
            });
        }

        if (TryParseTokenCallback(
            callback_data,
            confirm_delete_prefix,
            out var delete_token))
        {
            if (!string.Equals(delete_token, current.Token, StringComparison.Ordinal)
                || current.Kind != AssistantItemActionKind.Delete
                || current.Step != AssistantItemActionStep.Confirm
                || current.Item is null)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(
                    AssistantErrors.InvalidToken);
            }

            _store.Remove(chat_id);
            var result = await _inventory.DeleteItemAsync(
                current.Item.ItemId,
                cancellation_token);
            return result.IsFailure
                ? Reply(AssistantText.Warning($"No pude eliminar «{current.Item.Name}»: {result.Error!.Message}"))
                : Reply(BuildDeletedReply(current.Item));
        }

        if (TryParseTokenCallback(
            callback_data,
            confirm_move_prefix,
            out var move_token))
        {
            if (!string.Equals(move_token, current.Token, StringComparison.Ordinal)
                || current.Kind != AssistantItemActionKind.Move
                || current.Step != AssistantItemActionStep.Confirm
                || current.Item is null
                || current.Destination is null)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(
                    AssistantErrors.InvalidToken);
            }

            _store.Remove(chat_id);
            var result = await _inventory.MoveItemAsync(
                current.Item.ItemId,
                current.Destination.SpaceId,
                cancellation_token);
            return result.IsFailure
                ? Reply(AssistantText.Warning($"No pude mover «{current.Item.Name}»: {result.Error!.Message}"))
                : Reply(
                    AssistantText.Done($"Moví «{current.Item.Name}»") + "\n" +
                    $"{AssistantText.icon_location} Ahora está en {AssistantText.BoldPath(current.Destination.Path)}");
        }

        return Result<IReadOnlyList<AssistantReply>>.Failure(
            AssistantErrors.InvalidToken);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ContinueMoveAsync(
        long chat_id,
        AssistantPendingItemAction pending,
        CancellationToken cancellation_token)
    {
        if (!string.IsNullOrWhiteSpace(pending.DestinationQuery))
        {
            return await ResolveDestinationAsync(
                chat_id,
                pending,
                pending.DestinationQuery!,
                cancellation_token);
        }

        return await PromptDestinationAsync(chat_id, pending, cancellation_token);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ResolveDestinationAsync(
        long chat_id,
        AssistantPendingItemAction pending,
        string query,
        CancellationToken cancellation_token)
    {
        var search = await _inventory.FindDestinationsAsync(query, cancellation_token);
        if (search.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(search.Error!);
        }

        var matches = search.Value!;
        if (matches.Count == 0)
        {
            return await PromptDestinationAsync(
                chat_id,
                pending,
                cancellation_token,
                AssistantText.Warning($"No encontré ningún espacio llamado «{query}»."));
        }

        if (matches.Count == 1)
        {
            var confirmed = pending with
            {
                Step = AssistantItemActionStep.Confirm,
                Destination = matches[0]
            };
            _store.Set(chat_id, confirmed);
            return Reply(BuildMoveConfirmation(confirmed));
        }

        var visible = matches.Take(maximum_destination_matches).ToArray();
        var selecting = pending with
        {
            Step = AssistantItemActionStep.ChooseDestination,
            DestinationOptions = visible
        };
        _store.Set(chat_id, selecting);
        return Reply(BuildDestinationSelection(selecting, query));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> PromptDestinationAsync(
        long chat_id,
        AssistantPendingItemAction pending,
        CancellationToken cancellation_token,
        string? prefix_message = null)
    {
        var recent = await _inventory.ListRecentDestinationsAsync(
            maximum_destination_matches,
            cancellation_token);
        if (recent.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(recent.Error!);
        }

        var options = recent.Value!;
        var updated = pending with
        {
            Step = AssistantItemActionStep.ChooseDestination,
            DestinationOptions = options
        };
        _store.Set(chat_id, updated);
        return Reply(BuildDestinationPrompt(updated, prefix_message));
    }

    private AssistantPendingItemAction NewPending(
        long chat_id,
        AssistantItemActionKind kind,
        AssistantItemActionStep step,
        IReadOnlyList<AssistantItemMatch>? item_options = null,
        AssistantItemMatch? item = null,
        string? destination_query = null,
        IReadOnlyList<AssistantDestination>? destination_options = null,
        AssistantDestination? destination = null)
    {
        var now = _clock.UtcNow;
        var pending = new AssistantPendingItemAction(
            Guid.CreateVersion7().ToString("N"),
            kind,
            step,
            now,
            now.Add(pending_lifetime),
            item_options ?? [],
            item,
            destination_query,
            destination_options ?? [],
            destination);
        _store.Set(chat_id, pending);
        return pending;
    }

    private static string ParseDeleteQuery(string text)
    {
        var command = AssistantIntentParser.Parse(text);
        var argument = command.IsCommand ? command.Argument : text;
        return AssistantItemActionPlanner.TryParseDelete(
            command.IsCommand ? "eliminar " + argument : argument,
            out var query)
            ? query ?? string.Empty
            : CleanArgument(argument);
    }

    private static AssistantItemActionRequest? ParseMoveRequest(string text)
    {
        var command = AssistantIntentParser.Parse(text);
        var argument = command.IsCommand ? command.Argument : text;
        var parsed = AssistantItemActionPlanner.TryParseMove(
            command.IsCommand ? "mover " + argument : argument,
            out var request);
        if (parsed)
        {
            return request;
        }

        var cleaned = CleanArgument(argument);
        return cleaned.Length == 0
            ? null
            : new AssistantItemActionRequest(cleaned, null);
    }

    private static string CleanArgument(string value)
    {
        var words = (value ?? string.Empty)
            .Trim()
            .Trim('.', ',', ';', ':', '!', '?')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        while (words.Count > 0
            && words[0].ToLowerInvariant() is "el" or "la" or "los" or "las"
                or "un" or "una" or "al" or "a")
        {
            words.RemoveAt(0);
        }

        return string.Join(' ', words).Trim();
    }

    private static AssistantReply BuildItemSelection(
        AssistantPendingItemAction pending,
        string query)
    {
        var lines = new List<string>
        {
            AssistantText.Title(
                AssistantText.icon_search,
                $"Encontré {pending.ItemOptions.Count} artículos parecidos a «{query}»"),
            string.Empty
        };
        for (var index = 0; index < pending.ItemOptions.Count; index++)
        {
            var match = pending.ItemOptions[index];
            lines.Add(
                $"{index + 1}. {AssistantText.Bold(match.Name)} · " +
                AssistantText.Escape(FormatQuantity(match.TotalQuantity, match.Unit)));
            lines.Add($"    {AssistantText.icon_location} {AssistantText.Path(match.LocationPath)}");
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Question(
            pending.Kind == AssistantItemActionKind.Delete
                ? "¿Cuál querés eliminar?"
                : "¿Cuál querés mover?"));
        var buttons = pending.ItemOptions
            .Select((match, index) => AssistantText.Option(
                $"{AssistantText.icon_item} {match.Name} · {match.LocationPath}",
                $"{item_pick_prefix}{pending.Token}:{index}"))
            .Append(AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token))
            .ToArray();

        return new AssistantReply(string.Join('\n', lines)) { Buttons = buttons };
    }

    private static AssistantReply BuildDeleteConfirmation(
        AssistantPendingItemAction pending)
    {
        var item = pending.Item!;
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_delete, $"¿Eliminar «{item.Name}»?"),
            string.Empty,
            $"{AssistantText.icon_location} Ubicación: {AssistantText.BoldPath(item.LocationPath)}",
            AssistantText.Field(AssistantText.icon_quantity, "Cantidad", FormatQuantity(item.TotalQuantity, item.Unit)),
            AssistantText.Field(AssistantText.icon_category, "Categoría", item.CategoryName),
            string.Empty,
            AssistantText.Hint(
                "Deja de aparecer en el inventario, pero no se borra definitivamente de la base.")
        };

        return new AssistantReply(string.Join('\n', lines))
        {
            Buttons =
            [
                AssistantText.Action(AssistantText.confirm_delete_label, confirm_delete_prefix + pending.Token),
                AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token)
            ]
        };
    }

    private static AssistantReply BuildMoveConfirmation(
        AssistantPendingItemAction pending)
    {
        var item = pending.Item!;
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_move, $"¿Mover «{item.Name}»?"),
            string.Empty,
            $"📤 Desde: {AssistantText.Path(item.LocationPath)}",
            $"📥 Hacia: {AssistantText.BoldPath(pending.Destination!.Path)}",
            AssistantText.Field(AssistantText.icon_quantity, "Cantidad", FormatQuantity(item.TotalQuantity, item.Unit)),
            string.Empty,
            AssistantText.Hint("Se mueven todos los lotes con stock a ese espacio.")
        };

        return new AssistantReply(string.Join('\n', lines))
        {
            Buttons =
            [
                AssistantText.Action(AssistantText.confirm_move_label, confirm_move_prefix + pending.Token),
                AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token)
            ]
        };
    }

    private static AssistantReply BuildDestinationPrompt(
        AssistantPendingItemAction pending,
        string? prefix_message)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(prefix_message))
        {
            lines.Add(prefix_message);
            lines.Add(string.Empty);
        }

        if (pending.DestinationOptionsSafe.Count == 0)
        {
            lines.Add(AssistantText.Question("¿A qué espacio lo muevo?"));
            lines.Add(AssistantText.Hint("Escribí el nombre del espacio, por ejemplo: Heladera o Estante 2."));
        }
        else
        {
            lines.Add(AssistantText.Question("¿A qué espacio lo muevo?"));
            lines.Add(AssistantText.Hint("Si no está en la lista, tocá «Buscar otro espacio»."));
        }

        return new AssistantReply(string.Join('\n', lines))
        {
            Buttons = BuildDestinationButtons(pending)
        };
    }

    private static AssistantReply BuildDestinationSelection(
        AssistantPendingItemAction pending,
        string query)
    {
        var lines = new List<string>
        {
            AssistantText.Title(
                AssistantText.icon_search,
                $"Hay {pending.DestinationOptionsSafe.Count} espacios parecidos a «{query}»"),
            string.Empty
        };
        for (var index = 0; index < pending.DestinationOptionsSafe.Count; index++)
        {
            lines.Add($"{index + 1}. {AssistantText.Path(pending.DestinationOptionsSafe[index].Path)}");
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Question("¿Cuál es?"));
        return new AssistantReply(string.Join('\n', lines))
        {
            Buttons = BuildDestinationButtons(pending)
        };
    }

    private static List<AssistantButton> BuildDestinationButtons(
        AssistantPendingItemAction pending)
    {
        var buttons = new List<AssistantButton>();
        for (var index = 0; index < pending.DestinationOptionsSafe.Count; index++)
        {
            buttons.Add(AssistantText.Option(
                $"{AssistantText.icon_location} {pending.DestinationOptionsSafe[index].Name}",
                $"{destination_pick_prefix}{pending.Token}:{index}"));
        }

        buttons.Add(AssistantText.Action(
            AssistantText.search_destination_label,
            destination_other_prefix + pending.Token));
        buttons.Add(AssistantText.Action(
            AssistantText.cancel_label,
            cancel_prefix + pending.Token));
        return buttons;
    }

    private static AssistantReply BuildDeletedReply(AssistantItemMatch item) =>
        new(
            $"{AssistantText.Done($"Eliminé «{item.Name}»")}\n" +
            AssistantText.Hint("Ya no aparece en el inventario."));

    private static string BuildNotFoundReply(string query) =>
        $"{AssistantText.Warning($"No encontré «{query}» en el inventario.")}\n" +
        AssistantText.Hint("Probá con otro nombre o buscalo con /buscar.");

    private static Result<IReadOnlyList<AssistantReply>> Reply(
        AssistantReply reply) =>
        Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(reply));

    private static Result<IReadOnlyList<AssistantReply>> Reply(string message) =>
        Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(new AssistantReply(message)));

    private static bool TryParseIndexedCallback(
        string callback_data,
        string prefix,
        out string token,
        out int index)
    {
        token = string.Empty;
        index = -1;
        if (!callback_data.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var remainder = callback_data[prefix.Length..];
        var separator = remainder.IndexOf(':');
        if (separator <= 0 || separator == remainder.Length - 1)
        {
            return false;
        }

        token = remainder[..separator];
        return int.TryParse(
            remainder[(separator + 1)..],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out index);
    }

    private static bool TryParseTokenCallback(
        string callback_data,
        string prefix,
        out string token)
    {
        token = string.Empty;
        if (!callback_data.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        token = callback_data[prefix.Length..];
        return token.Length > 0;
    }

    private static string FormatQuantity(decimal quantity, UnitOfMeasure unit) =>
        AssistantText.Quantity(quantity, unit);
}
