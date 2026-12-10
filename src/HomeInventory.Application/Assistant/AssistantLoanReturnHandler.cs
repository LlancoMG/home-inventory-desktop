using System.Globalization;
using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

public enum AssistantLoanReturnStep
{
    ChooseLoan,
    ChooseDestination,
    Confirm
}

/// <summary>
/// Devolución en curso de un chat. Por defecto vuelve al espacio del que salió
/// el préstamo; <see cref="Destination"/> lo reemplaza si se elige otro lugar.
/// </summary>
public sealed record AssistantPendingLoanReturn(
    string Token,
    AssistantLoanReturnStep Step,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt)
{
    public IReadOnlyList<AssistantLoanInfo> LoanOptions { get; init; } = [];

    public AssistantLoanInfo? Loan { get; init; }

    public IReadOnlyList<AssistantDestination> DestinationOptions { get; init; } = [];

    public AssistantDestination? Destination { get; init; }

    public Guid? DestinationSpaceId => Destination?.SpaceId ?? Loan?.OriginSpaceId;

    public string DestinationPath => Destination?.Path ?? Loan?.OriginPath ?? string.Empty;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;
}

public sealed class AssistantLoanReturnStore
{
    private readonly object _sync = new();
    private readonly Dictionary<long, AssistantPendingLoanReturn> _pending = new();

    public bool TryGet(long chat_id, DateTimeOffset now, out AssistantPendingLoanReturn? pending)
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

    public void Set(long chat_id, AssistantPendingLoanReturn pending)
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
/// Consulta de préstamos pendientes y registro de devoluciones desde el chat.
/// La devolución muestra un resumen y se registra solo al confirmar con
/// botones; repone el stock con el mismo caso de uso que la pantalla de
/// Préstamos.
/// </summary>
public sealed class AssistantLoanReturnHandler
{
    public const int maximum_loan_options = 8;
    public const int maximum_listed_loans = 30;
    public const int maximum_destination_options = 5;

    public const string loan_pick_prefix = "lri:";
    public const string destination_pick_prefix = "lrd:";
    public const string other_place_prefix = "lrw:";
    public const string search_destination_prefix = "lro:";
    public const string confirm_prefix = "lrk:";
    public const string cancel_prefix = "lrx:";

    /// <summary>Botón de la lista de préstamos que empieza una devolución.</summary>
    public const string start_return_callback = "lrs";

    public const string cancelled_detail = "No se registró ninguna devolución.";

    public static readonly TimeSpan pending_lifetime = TimeSpan.FromMinutes(10);

    private readonly IAssistantInventory _inventory;
    private readonly IClock _clock;
    private readonly AssistantLoanReturnStore _store;

    public AssistantLoanReturnHandler(
        IAssistantInventory inventory,
        IClock clock,
        AssistantLoanReturnStore? store = null)
    {
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _store = store ?? new AssistantLoanReturnStore();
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

    public static bool IsReturnCallback(string? callback_data)
    {
        if (string.IsNullOrWhiteSpace(callback_data))
        {
            return false;
        }

        return callback_data == start_return_callback
            || callback_data.StartsWith(loan_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(destination_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(other_place_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(search_destination_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(confirm_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(cancel_prefix, StringComparison.Ordinal);
    }

    /// <summary>
    /// Lista los préstamos sin devolver, opcionalmente de un contacto. Si hay
    /// alguno, suma el botón para registrar una devolución.
    /// </summary>
    public async Task<Result<IReadOnlyList<AssistantReply>>> ListAsync(
        string? text,
        CancellationToken cancellation_token = default)
    {
        var loans = await _inventory.ListOpenLoansAsync(cancellation_token);
        if (loans.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(loans.Error!);
        }

        var contact = ParseListContact(text);
        var visible = contact is null
            ? loans.Value!
            : loans.Value!
                .Where(loan => ContactMatches(loan.ContactName, contact))
                .ToArray();
        if (visible.Count == 0)
        {
            return Reply(contact is null
                ? $"{AssistantText.Title(AssistantText.icon_loan, "No tenés nada prestado")}\n" +
                    AssistantText.Hint("Para registrar uno escribí «Prestale el taladro a Juan» o /prestar.")
                : $"{AssistantText.Title(AssistantText.icon_loan, $"No le prestaste nada a {contact}")}\n" +
                    AssistantText.Hint("Para ver todos los préstamos enviá /prestamos."));
        }

        var title = contact is null
            ? $"Préstamos pendientes ({visible.Count})"
            : $"Préstamos a {contact} ({visible.Count})";
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_loan, title),
            string.Empty
        };
        foreach (var loan in visible.Take(maximum_listed_loans))
        {
            lines.Add(
                $"• {AssistantText.Bold(loan.ItemName)} — " +
                $"{AssistantText.Escape(AssistantText.Quantity(loan.Quantity, loan.Unit))} · " +
                $"{AssistantText.icon_contact} {AssistantText.Escape(loan.ContactName)}");
            lines.Add($"    {DescribeDueDate(loan)}");
        }

        if (visible.Count > maximum_listed_loans)
        {
            lines.Add(AssistantText.Hint($"… y {visible.Count - maximum_listed_loans} más. Mirá el resto en Préstamos de la app."));
        }

        var overdue = visible.Count(loan => loan.IsOverdue);
        if (overdue > 0)
        {
            lines.Add(string.Empty);
            lines.Add($"{AssistantText.icon_overdue} {AssistantText.Bold(AssistantText.Count(overdue, "préstamo vencido", "préstamos vencidos"))}");
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Hint("Cuando te devuelvan algo, escribí «Juan me devolvió el taladro» o tocá el botón."));
        return Reply(new AssistantReply(string.Join('\n', lines))
        {
            Buttons = [AssistantText.Action(AssistantText.register_return_label, start_return_callback)]
        });
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> StartAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token = default)
    {
        if (_store.TryGet(chat_id, _clock.UtcNow, out _))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.OperationInProgress);
        }

        var request = ParseRequest(text);
        var loans = await _inventory.ListOpenLoansAsync(cancellation_token);
        if (loans.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(loans.Error!);
        }

        if (loans.Value!.Count == 0)
        {
            return Reply(
                $"{AssistantText.Title(AssistantText.icon_loan, "No tenés nada prestado")}\n" +
                AssistantText.Hint("No hay devoluciones pendientes."));
        }

        var matches = loans.Value!
            .Where(loan => ItemMatches(loan.ItemName, request.ItemQuery)
                && (request.ContactName is null || ContactMatches(loan.ContactName, request.ContactName)))
            .ToArray();
        if (matches.Length == 0 && request.ContactName is not null && request.ItemQuery.Length > 0)
        {
            // El contacto puede estar mal escrito: se busca solo por artículo.
            matches = loans.Value!
                .Where(loan => ItemMatches(loan.ItemName, request.ItemQuery))
                .ToArray();
        }

        if (matches.Length == 0)
        {
            var subject = request.ItemQuery.Length > 0 ? request.ItemQuery : request.ContactName ?? string.Empty;
            return Reply(
                AssistantText.Warning($"No encontré préstamos pendientes de «{subject}».") + "\n" +
                AssistantText.Hint("Mirá la lista con /prestamos."));
        }

        var now = _clock.UtcNow;
        var pending = new AssistantPendingLoanReturn(
            Guid.CreateVersion7().ToString("N"),
            AssistantLoanReturnStep.ChooseLoan,
            now,
            now.Add(pending_lifetime));
        if (matches.Length == 1)
        {
            return await SelectLoanAsync(chat_id, pending with { Loan = matches[0] }, cancellation_token);
        }

        var choosing = pending with { LoanOptions = matches.Take(maximum_loan_options).ToArray() };
        _store.Set(chat_id, choosing);
        return Reply(BuildLoanSelection(choosing));
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> HandlePendingTextAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token = default)
    {
        if (!_store.TryGet(chat_id, _clock.UtcNow, out var pending) || pending is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.NothingPending);
        }

        if (pending.Step != AssistantLoanReturnStep.ChooseDestination)
        {
            return Reply(AssistantText.Warning("Usá los botones del mensaje anterior o enviá /cancelar."));
        }

        var query = (text ?? string.Empty).Trim();
        if (query.Length == 0)
        {
            return Reply(BuildDestinationPrompt(pending, null));
        }

        var search = await _inventory.FindDestinationsAsync(query, cancellation_token);
        if (search.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(search.Error!);
        }

        var matches = search.Value!;
        if (matches.Count == 1)
        {
            var confirming = pending with
            {
                Step = AssistantLoanReturnStep.Confirm,
                Destination = matches[0]
            };
            _store.Set(chat_id, confirming);
            return Reply(BuildConfirmation(confirming));
        }

        var updated = pending with { DestinationOptions = matches.Take(maximum_destination_options).ToArray() };
        _store.Set(chat_id, updated);
        return Reply(BuildDestinationPrompt(
            updated,
            matches.Count == 0
                ? AssistantText.Warning($"No encontré ningún espacio llamado «{query}».")
                : AssistantText.Title(AssistantText.icon_search, $"Hay {matches.Count} espacios parecidos a «{query}»")));
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> HandleCallbackAsync(
        long chat_id,
        string callback_data,
        CancellationToken cancellation_token = default)
    {
        if (callback_data == start_return_callback)
        {
            return await StartAsync(chat_id, string.Empty, cancellation_token);
        }

        if (string.IsNullOrWhiteSpace(callback_data)
            || !_store.TryGet(chat_id, _clock.UtcNow, out var current)
            || current is null)
        {
            return InvalidToken();
        }

        if (TryParseTokenCallback(callback_data, cancel_prefix, out var token))
        {
            if (!IsCurrent(current, token))
            {
                return InvalidToken();
            }

            _store.Remove(chat_id);
            return Reply(AssistantText.Cancelled(cancelled_detail));
        }

        if (TryParseIndexedCallback(callback_data, loan_pick_prefix, out token, out var index))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanReturnStep.ChooseLoan
                || index < 0
                || index >= current.LoanOptions.Count)
            {
                return InvalidToken();
            }

            return await SelectLoanAsync(chat_id, current with { Loan = current.LoanOptions[index] }, cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, other_place_prefix, out token))
        {
            if (!IsCurrent(current, token) || current.Step != AssistantLoanReturnStep.Confirm)
            {
                return InvalidToken();
            }

            return await PromptDestinationAsync(chat_id, current, null, cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, search_destination_prefix, out token))
        {
            if (!IsCurrent(current, token) || current.Step != AssistantLoanReturnStep.ChooseDestination)
            {
                return InvalidToken();
            }

            return Reply(new AssistantReply(
                AssistantText.Question("¿Cómo se llama el espacio?") + "\n" +
                AssistantText.Hint("Escribilo, por ejemplo: Garage, Placard o Estante 2."))
            {
                Buttons = [CancelButton(current)]
            });
        }

        if (TryParseIndexedCallback(callback_data, destination_pick_prefix, out token, out index))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanReturnStep.ChooseDestination
                || index < 0
                || index >= current.DestinationOptions.Count)
            {
                return InvalidToken();
            }

            var confirming = current with
            {
                Step = AssistantLoanReturnStep.Confirm,
                Destination = current.DestinationOptions[index]
            };
            _store.Set(chat_id, confirming);
            return Reply(BuildConfirmation(confirming));
        }

        if (TryParseTokenCallback(callback_data, confirm_prefix, out token))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanReturnStep.Confirm
                || current.Loan is null
                || current.DestinationSpaceId is null)
            {
                return InvalidToken();
            }

            _store.Remove(chat_id);
            var loan = current.Loan;
            var result = await _inventory.ReturnLoanAsync(
                loan.LoanId,
                current.DestinationSpaceId.Value,
                cancellation_token);
            if (result.IsFailure)
            {
                return Reply(AssistantText.Warning($"No pude registrar la devolución de «{loan.ItemName}»: {result.Error!.Message}"));
            }

            return Reply(
                AssistantText.Done($"{loan.ContactName} devolvió «{loan.ItemName}»") + "\n\n" +
                AssistantText.Field(AssistantText.icon_quantity, "Cantidad", AssistantText.Quantity(loan.Quantity, loan.Unit)) + "\n" +
                $"📥 Guardado en: {AssistantText.BoldPath(current.DestinationPath)}\n\n" +
                AssistantText.Hint("Volvió al stock y el préstamo quedó cerrado."));
        }

        return InvalidToken();
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> SelectLoanAsync(
        long chat_id,
        AssistantPendingLoanReturn pending,
        CancellationToken cancellation_token)
    {
        if (pending.Loan!.OriginSpaceId is null)
        {
            // El espacio de origen ya no existe: hay que elegir dónde guardarlo.
            return await PromptDestinationAsync(
                chat_id,
                pending,
                AssistantText.Warning("El lugar del que salió ya no existe."),
                cancellation_token);
        }

        var confirming = pending with { Step = AssistantLoanReturnStep.Confirm };
        _store.Set(chat_id, confirming);
        return Reply(BuildConfirmation(confirming));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> PromptDestinationAsync(
        long chat_id,
        AssistantPendingLoanReturn pending,
        string? notice,
        CancellationToken cancellation_token)
    {
        var recent = await _inventory.ListRecentDestinationsAsync(
            maximum_destination_options,
            cancellation_token);
        if (recent.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(recent.Error!);
        }

        var updated = pending with
        {
            Step = AssistantLoanReturnStep.ChooseDestination,
            DestinationOptions = recent.Value!
        };
        _store.Set(chat_id, updated);
        return Reply(BuildDestinationPrompt(updated, notice));
    }

    private static AssistantReply BuildLoanSelection(AssistantPendingLoanReturn pending)
    {
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_loan, $"Hay {pending.LoanOptions.Count} préstamos que coinciden"),
            string.Empty
        };
        for (var index = 0; index < pending.LoanOptions.Count; index++)
        {
            var loan = pending.LoanOptions[index];
            lines.Add(
                $"{index + 1}. {AssistantText.Bold(loan.ItemName)} — " +
                $"{AssistantText.Escape(AssistantText.Quantity(loan.Quantity, loan.Unit))} · " +
                $"{AssistantText.icon_contact} {AssistantText.Escape(loan.ContactName)}");
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Question("¿Cuál te devolvieron?"));
        var buttons = pending.LoanOptions
            .Select((loan, index) => AssistantText.Option(
                $"{AssistantText.icon_loan} {loan.ItemName} · {loan.ContactName}",
                $"{loan_pick_prefix}{pending.Token}:{index}"))
            .Append(CancelButton(pending))
            .ToArray();
        return new AssistantReply(string.Join('\n', lines)) { Buttons = buttons };
    }

    private static AssistantReply BuildConfirmation(AssistantPendingLoanReturn pending)
    {
        var loan = pending.Loan!;
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_return, $"¿{loan.ContactName} devolvió «{loan.ItemName}»?"),
            string.Empty,
            AssistantText.Field(AssistantText.icon_quantity, "Cantidad", AssistantText.Quantity(loan.Quantity, loan.Unit)),
            DescribeDueDate(loan),
            $"📥 Vuelve a: {AssistantText.BoldPath(pending.DestinationPath)}",
            string.Empty,
            AssistantText.Hint("Se repone en el stock y el préstamo queda cerrado.")
        };

        return new AssistantReply(string.Join('\n', lines))
        {
            Buttons =
            [
                AssistantText.Action(AssistantText.confirm_return_label, confirm_prefix + pending.Token),
                CancelButton(pending),
                AssistantText.Action(AssistantText.other_place_label, other_place_prefix + pending.Token)
            ]
        };
    }

    private static AssistantReply BuildDestinationPrompt(AssistantPendingLoanReturn pending, string? notice)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(notice))
        {
            lines.Add(notice);
            lines.Add(string.Empty);
        }

        lines.Add(AssistantText.Question("¿Dónde lo guardás?"));
        lines.Add(AssistantText.Hint(pending.DestinationOptions.Count == 0
            ? "Escribí el nombre del espacio, por ejemplo: Garage o Estante 2."
            : "Elegí un espacio o escribí otro nombre."));
        var buttons = new List<AssistantButton>();
        for (var index = 0; index < pending.DestinationOptions.Count; index++)
        {
            buttons.Add(AssistantText.Option(
                $"{AssistantText.icon_location} {pending.DestinationOptions[index].Name}",
                $"{destination_pick_prefix}{pending.Token}:{index}"));
        }

        buttons.Add(AssistantText.Action(AssistantText.search_destination_label, search_destination_prefix + pending.Token));
        buttons.Add(CancelButton(pending));
        return new AssistantReply(string.Join('\n', lines)) { Buttons = buttons };
    }

    /// <summary>Línea de fecha prevista, marcada si el préstamo ya venció.</summary>
    public static string DescribeDueDate(AssistantLoanInfo loan) =>
        loan.IsOverdue
            ? $"{AssistantText.icon_overdue} Vencido: tenía que volver el {AssistantText.Bold(AssistantText.Date(loan.ExpectedReturnDate))}"
            : AssistantText.Field(AssistantText.icon_expiry, "Vuelve el", AssistantText.Date(loan.ExpectedReturnDate));

    private static AssistantLoanReturnRequest ParseRequest(string text)
    {
        var command = AssistantIntentParser.Parse(text);
        if (command.IsCommand)
        {
            var argument = command.Argument.Trim();
            return AssistantLoanPlanner.TryParseReturn("devolvió " + argument, out var from_command)
                && from_command is not null
                ? from_command
                : new AssistantLoanReturnRequest(argument);
        }

        return AssistantLoanPlanner.TryParseReturn(text, out var request) && request is not null
            ? request
            : new AssistantLoanReturnRequest(string.Empty);
    }

    private static string? ParseListContact(string? text)
    {
        var command = AssistantIntentParser.Parse(text);
        if (command.IsCommand)
        {
            return string.IsNullOrWhiteSpace(command.Argument) ? null : command.Argument.Trim();
        }

        return AssistantLoanPlanner.ParseLoanListContact(text);
    }

    private static bool ItemMatches(string item_name, string query)
    {
        var wanted = AssistantTextNormalizer.ForComparison(query);
        if (wanted.Length == 0)
        {
            return true;
        }

        var name = AssistantTextNormalizer.ForComparison(item_name);
        return wanted
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word => name.Contains(TrimPlural(word), StringComparison.Ordinal));
    }

    private static bool ContactMatches(string contact_name, string query)
    {
        var wanted = AssistantTextNormalizer.ForComparison(query);
        var name = AssistantTextNormalizer.ForComparison(contact_name);
        return wanted.Length == 0
            || name.Contains(wanted, StringComparison.Ordinal)
            || wanted.Contains(name, StringComparison.Ordinal);
    }

    // «sillas» debe encontrar «Silla plegable».
    private static string TrimPlural(string word) =>
        word.Length > 3 && word.EndsWith('s') ? word[..^1] : word;

    private static AssistantButton CancelButton(AssistantPendingLoanReturn pending) =>
        AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token);

    private static bool IsCurrent(AssistantPendingLoanReturn pending, string token) =>
        string.Equals(token, pending.Token, StringComparison.Ordinal);

    private static Result<IReadOnlyList<AssistantReply>> InvalidToken() =>
        Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);

    private static Result<IReadOnlyList<AssistantReply>> Reply(AssistantReply reply) =>
        Result<IReadOnlyList<AssistantReply>>.Success(AssistantMessageChunker.Split(reply));

    private static Result<IReadOnlyList<AssistantReply>> Reply(string message) =>
        Reply(new AssistantReply(message));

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
}
