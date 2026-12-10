using System.Globalization;
using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

public enum AssistantLoanStep
{
    ChooseItem,
    ChooseLot,
    ChooseQuantity,
    ChooseContact,
    ChooseReturnDate,
    Confirm
}

/// <summary>
/// Préstamo en curso de un chat. Cada dato que falta se pide en un paso; el
/// contacto nuevo recién se crea al confirmar, para no dejar contactos sueltos
/// si se cancela.
/// </summary>
public sealed record AssistantPendingLoan(
    string Token,
    AssistantLoanStep Step,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    AssistantLoanRequest Request)
{
    public IReadOnlyList<AssistantItemMatch> ItemOptions { get; init; } = [];

    public AssistantItemMatch? Item { get; init; }

    public IReadOnlyList<AssistantItemLot> LotOptions { get; init; } = [];

    public AssistantItemLot? Lot { get; init; }

    public decimal? Quantity { get; init; }

    public IReadOnlyList<AssistantContact> ContactOptions { get; init; } = [];

    public AssistantContact? Contact { get; init; }

    public string? NewContactName { get; init; }

    public DateOnly? ReturnDate { get; init; }

    public bool HasContact => Contact is not null || NewContactName is not null;

    public string ContactName => Contact?.Name ?? NewContactName ?? string.Empty;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;
}

public sealed class AssistantLoanStore
{
    private readonly object _sync = new();
    private readonly Dictionary<long, AssistantPendingLoan> _pending = new();

    public bool TryGet(long chat_id, DateTimeOffset now, out AssistantPendingLoan? pending)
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

    public void Set(long chat_id, AssistantPendingLoan pending)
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
/// Registra préstamos desde el chat: busca el artículo, pide el lote, la
/// cantidad, el contacto y la fecha de devolución que falten, muestra un
/// resumen y presta solo después de la confirmación con botones. Usa el mismo
/// caso de uso que la pantalla de Préstamos, así que descuenta el stock.
/// </summary>
public sealed class AssistantLoanHandler
{
    public const int maximum_item_matches = 5;
    public const int maximum_lot_options = 5;
    public const int maximum_contact_options = 6;
    public const int default_return_days = 7;

    public const string item_pick_prefix = "lni:";
    public const string lot_pick_prefix = "lnl:";
    public const string quantity_pick_prefix = "lnq:";
    public const string contact_pick_prefix = "lnc:";
    public const string new_contact_prefix = "lnn:";
    public const string return_date_pick_prefix = "lnd:";
    public const string change_contact_prefix = "lnp:";
    public const string change_return_date_prefix = "lnf:";
    public const string confirm_prefix = "lnk:";
    public const string cancel_prefix = "lnx:";

    public const string cancelled_detail = "No se prestó nada.";

    public static readonly TimeSpan pending_lifetime = TimeSpan.FromMinutes(10);

    /// <summary>Plazos ofrecidos como botones: etiqueta y días.</summary>
    public static readonly IReadOnlyList<(string Label, int Days)> return_date_options =
    [
        ("1 semana", 7),
        ("2 semanas", 14),
        ("1 mes", 30),
        ("3 meses", 90)
    ];

    private readonly IAssistantInventory _inventory;
    private readonly IClock _clock;
    private readonly AssistantLoanStore _store;

    public AssistantLoanHandler(
        IAssistantInventory inventory,
        IClock clock,
        AssistantLoanStore? store = null)
    {
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _store = store ?? new AssistantLoanStore();
    }

    private DateOnly Today => DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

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

    public static bool IsLoanCallback(string? callback_data)
    {
        if (string.IsNullOrWhiteSpace(callback_data))
        {
            return false;
        }

        return callback_data.StartsWith(item_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(lot_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(quantity_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(contact_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(new_contact_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(return_date_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(change_contact_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(change_return_date_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(confirm_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(cancel_prefix, StringComparison.Ordinal);
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> StartAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token = default)
    {
        if (_store.TryGet(chat_id, _clock.UtcNow, out _))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.OperationInProgress);
        }

        var request = ParseRequest(text);
        if (request.ItemQuery.Length == 0)
        {
            return Reply(
                AssistantText.Question("¿Qué querés prestar?") + "\n" +
                AssistantText.Hint("Por ejemplo: «Prestale el taladro a Juan por una semana» o /prestar taladro."));
        }

        var search = await _inventory.SearchAsync(request.ItemQuery, cancellation_token);
        if (search.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(search.Error!);
        }

        var matches = search.Value!
            .Where(match => match.Lots.Any(lot => lot.Quantity > 0))
            .ToArray();
        if (matches.Length == 0)
        {
            return Reply(search.Value!.Count == 0
                ? BuildNotFoundReply(request.ItemQuery)
                : AssistantText.Warning($"No hay stock de «{request.ItemQuery}» para prestar.") + "\n" +
                    AssistantText.Hint("Solo se pueden prestar artículos con cantidad disponible."));
        }

        var now = _clock.UtcNow;
        var pending = new AssistantPendingLoan(
            Guid.CreateVersion7().ToString("N"),
            AssistantLoanStep.ChooseItem,
            now,
            now.Add(pending_lifetime),
            request);

        if (matches.Length > 1)
        {
            var selecting = pending with { ItemOptions = matches.Take(maximum_item_matches).ToArray() };
            _store.Set(chat_id, selecting);
            return Reply(BuildItemSelection(selecting, request.ItemQuery));
        }

        return await AdvanceAsync(chat_id, pending with { Item = matches[0] }, null, cancellation_token);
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

        var value = (text ?? string.Empty).Trim();
        switch (pending.Step)
        {
            case AssistantLoanStep.ChooseQuantity:
                var available = pending.Lot!.Quantity;
                if (!AssistantLoanPlanner.TryParseQuantityWord(value, out var quantity)
                    || quantity <= 0
                    || quantity > available)
                {
                    return Reply(BuildQuantityPrompt(
                        pending,
                        AssistantText.Warning(
                            $"Escribí una cantidad entre 1 y {AssistantText.Quantity(available, pending.Item!.Unit)}.")));
                }

                return await AdvanceAsync(chat_id, pending with { Quantity = quantity }, null, cancellation_token);
            case AssistantLoanStep.ChooseContact:
                if (value.Length == 0)
                {
                    return Reply(BuildContactPrompt(pending, null));
                }

                return await ResolveContactAsync(chat_id, pending, value, cancellation_token);
            case AssistantLoanStep.ChooseReturnDate:
                var return_date = AssistantLoanPlanner.ParseReturnDate(value, Today);
                if (return_date is null || return_date < Today)
                {
                    return Reply(BuildReturnDatePrompt(
                        pending,
                        AssistantText.Warning("No entendí la fecha. Escribila como 20/12 o elegí un plazo.")));
                }

                return await AdvanceAsync(chat_id, pending with { ReturnDate = return_date }, null, cancellation_token);
            default:
                return Reply(AssistantText.Warning("Usá los botones del mensaje anterior o enviá /cancelar."));
        }
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> HandleCallbackAsync(
        long chat_id,
        string callback_data,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(callback_data)
            || !_store.TryGet(chat_id, _clock.UtcNow, out var current)
            || current is null)
        {
            return InvalidToken();
        }

        if (TryParseTokenCallback(callback_data, cancel_prefix, out var cancel_token))
        {
            if (!IsCurrent(current, cancel_token))
            {
                return InvalidToken();
            }

            _store.Remove(chat_id);
            return Reply(AssistantText.Cancelled(cancelled_detail));
        }

        if (TryParseIndexedCallback(callback_data, item_pick_prefix, out var token, out var index))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanStep.ChooseItem
                || index < 0
                || index >= current.ItemOptions.Count)
            {
                return InvalidToken();
            }

            return await AdvanceAsync(chat_id, current with { Item = current.ItemOptions[index] }, null, cancellation_token);
        }

        if (TryParseIndexedCallback(callback_data, lot_pick_prefix, out token, out index))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanStep.ChooseLot
                || index < 0
                || index >= current.LotOptions.Count)
            {
                return InvalidToken();
            }

            return await AdvanceAsync(chat_id, current with { Lot = current.LotOptions[index] }, null, cancellation_token);
        }

        if (TryParseIndexedCallback(callback_data, quantity_pick_prefix, out token, out index))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanStep.ChooseQuantity
                || index is < 0 or > 1)
            {
                return InvalidToken();
            }

            var quantity = index == 0 ? Math.Min(1m, current.Lot!.Quantity) : current.Lot!.Quantity;
            return await AdvanceAsync(chat_id, current with { Quantity = quantity }, null, cancellation_token);
        }

        if (TryParseIndexedCallback(callback_data, contact_pick_prefix, out token, out index))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanStep.ChooseContact
                || index < 0
                || index >= current.ContactOptions.Count)
            {
                return InvalidToken();
            }

            return await AdvanceAsync(
                chat_id,
                current with { Contact = current.ContactOptions[index], NewContactName = null },
                null,
                cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, new_contact_prefix, out token))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanStep.ChooseContact
                || string.IsNullOrWhiteSpace(current.Request.ContactName))
            {
                return InvalidToken();
            }

            return await AdvanceAsync(
                chat_id,
                current with { Contact = null, NewContactName = current.Request.ContactName },
                null,
                cancellation_token);
        }

        if (TryParseIndexedCallback(callback_data, return_date_pick_prefix, out token, out index))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanStep.ChooseReturnDate
                || index < 0
                || index >= return_date_options.Count)
            {
                return InvalidToken();
            }

            return await AdvanceAsync(
                chat_id,
                current with { ReturnDate = Today.AddDays(return_date_options[index].Days) },
                null,
                cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, change_contact_prefix, out token))
        {
            if (!IsCurrent(current, token) || current.Step != AssistantLoanStep.Confirm)
            {
                return InvalidToken();
            }

            var changing = current with
            {
                Contact = null,
                NewContactName = null,
                Request = current.Request with { ContactName = null }
            };
            return await AdvanceAsync(chat_id, changing, null, cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, change_return_date_prefix, out token))
        {
            if (!IsCurrent(current, token) || current.Step != AssistantLoanStep.Confirm)
            {
                return InvalidToken();
            }

            // Se descarta también la fecha de la frase para que se vuelva a preguntar.
            var changing_date = current with
            {
                ReturnDate = null,
                Request = current.Request with { ReturnDate = null }
            };
            return await AdvanceAsync(chat_id, changing_date, null, cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, confirm_prefix, out token))
        {
            if (!IsCurrent(current, token)
                || current.Step != AssistantLoanStep.Confirm
                || current.Item is null
                || current.Lot is null
                || current.Quantity is null
                || current.ReturnDate is null
                || !current.HasContact)
            {
                return InvalidToken();
            }

            _store.Remove(chat_id);
            return await LendAsync(current, cancellation_token);
        }

        return InvalidToken();
    }

    /// <summary>
    /// Completa en orden el lote, la cantidad, el contacto y la fecha. Lo que
    /// se puede deducir se completa solo; lo demás se pregunta.
    /// </summary>
    private async Task<Result<IReadOnlyList<AssistantReply>>> AdvanceAsync(
        long chat_id,
        AssistantPendingLoan pending,
        string? notice,
        CancellationToken cancellation_token)
    {
        var item = pending.Item!;
        if (pending.Lot is null)
        {
            var lots = item.Lots.Where(lot => lot.Quantity > 0).ToArray();
            if (lots.Length == 0)
            {
                _store.Remove(chat_id);
                return Reply(AssistantText.Warning($"No hay stock de «{item.Name}» para prestar."));
            }

            if (lots.Length > 1)
            {
                var choosing = pending with
                {
                    Step = AssistantLoanStep.ChooseLot,
                    LotOptions = lots
                        .OrderBy(lot => lot.ExpiryDate ?? DateOnly.MaxValue)
                        .Take(maximum_lot_options)
                        .ToArray()
                };
                _store.Set(chat_id, choosing);
                return Reply(BuildLotSelection(choosing));
            }

            pending = pending with { Lot = lots[0] };
        }

        if (pending.Quantity is null)
        {
            var available = pending.Lot!.Quantity;
            if (pending.Request.Quantity is { } requested)
            {
                if (requested <= available)
                {
                    pending = pending with { Quantity = requested };
                }
                else
                {
                    var asking = pending with { Step = AssistantLoanStep.ChooseQuantity };
                    _store.Set(chat_id, asking);
                    return Reply(BuildQuantityPrompt(
                        asking,
                        AssistantText.Warning(
                            $"Pediste {AssistantText.Quantity(requested, item.Unit)}, pero hay {AssistantText.Quantity(available, item.Unit)}.")));
                }
            }
            else if (available <= 1m)
            {
                pending = pending with { Quantity = available };
            }
            else
            {
                var asking = pending with { Step = AssistantLoanStep.ChooseQuantity };
                _store.Set(chat_id, asking);
                return Reply(BuildQuantityPrompt(asking, notice));
            }
        }

        if (!pending.HasContact)
        {
            if (!string.IsNullOrWhiteSpace(pending.Request.ContactName))
            {
                return await ResolveContactAsync(chat_id, pending, pending.Request.ContactName!, cancellation_token);
            }

            var contacts = await _inventory.ListContactsAsync(cancellation_token);
            if (contacts.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(contacts.Error!);
            }

            var asking = pending with
            {
                Step = AssistantLoanStep.ChooseContact,
                ContactOptions = contacts.Value!.Take(maximum_contact_options).ToArray()
            };
            _store.Set(chat_id, asking);
            return Reply(BuildContactPrompt(asking, notice));
        }

        if (pending.ReturnDate is null)
        {
            if (pending.Request.ReturnDate is { } requested_date && requested_date >= Today)
            {
                pending = pending with { ReturnDate = requested_date };
            }
            else
            {
                var asking = pending with
                {
                    Step = AssistantLoanStep.ChooseReturnDate,
                    Request = pending.Request with { ReturnDate = null }
                };
                _store.Set(chat_id, asking);
                return Reply(BuildReturnDatePrompt(asking, notice));
            }
        }

        var confirming = pending with { Step = AssistantLoanStep.Confirm };
        _store.Set(chat_id, confirming);
        return Reply(BuildConfirmation(confirming));
    }

    /// <summary>
    /// Busca el contacto por nombre sin distinguir mayúsculas ni tildes. Un
    /// nombre exacto se usa directo; uno que no existe se ofrece como contacto
    /// nuevo, que se crea al confirmar.
    /// </summary>
    private async Task<Result<IReadOnlyList<AssistantReply>>> ResolveContactAsync(
        long chat_id,
        AssistantPendingLoan pending,
        string name,
        CancellationToken cancellation_token)
    {
        var contacts = await _inventory.ListContactsAsync(cancellation_token);
        if (contacts.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(contacts.Error!);
        }

        var wanted = AssistantTextNormalizer.ForComparison(name);
        if (wanted.Length == 0)
        {
            var asking = pending with { Step = AssistantLoanStep.ChooseContact, ContactOptions = [] };
            _store.Set(chat_id, asking);
            return Reply(BuildContactPrompt(asking, null));
        }

        var exact = contacts.Value!
            .Where(contact => AssistantTextNormalizer.ForComparison(contact.Name) == wanted)
            .ToArray();
        var updated_request = pending.Request with { ContactName = name };
        if (exact.Length == 1)
        {
            return await AdvanceAsync(
                chat_id,
                pending with { Request = updated_request, Contact = exact[0], NewContactName = null },
                null,
                cancellation_token);
        }

        var similar = contacts.Value!
            .Where(contact => AssistantTextNormalizer.ForComparison(contact.Name).Contains(wanted, StringComparison.Ordinal)
                || wanted.Contains(AssistantTextNormalizer.ForComparison(contact.Name), StringComparison.Ordinal))
            .Take(maximum_contact_options)
            .ToArray();
        if (similar.Length == 0)
        {
            return await AdvanceAsync(
                chat_id,
                pending with { Request = updated_request, Contact = null, NewContactName = name },
                null,
                cancellation_token);
        }

        var choosing = pending with
        {
            Step = AssistantLoanStep.ChooseContact,
            Request = updated_request,
            ContactOptions = similar
        };
        _store.Set(chat_id, choosing);
        return Reply(BuildContactPrompt(choosing, null));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> LendAsync(
        AssistantPendingLoan pending,
        CancellationToken cancellation_token)
    {
        var item = pending.Item!;
        var contact = pending.Contact;
        if (contact is null)
        {
            var created = await _inventory.CreateContactAsync(pending.NewContactName!, cancellation_token);
            if (created.IsFailure)
            {
                return Reply(AssistantText.Warning(
                    $"No pude crear el contacto «{pending.NewContactName}»: {created.Error!.Message}"));
            }

            contact = created.Value!;
        }

        var result = await _inventory.LendAsync(
            new AssistantNewLoan(
                pending.Lot!.LotId,
                contact.ContactId,
                pending.Quantity!.Value,
                pending.ReturnDate!.Value),
            cancellation_token);
        if (result.IsFailure)
        {
            return Reply(AssistantText.Warning($"No pude prestar «{item.Name}»: {result.Error!.Message}"));
        }

        var lines = new List<string>
        {
            AssistantText.Done($"Presté «{item.Name}» a {contact.Name}"),
            string.Empty,
            AssistantText.Field(AssistantText.icon_quantity, "Cantidad", AssistantText.Quantity(pending.Quantity.Value, item.Unit)),
            AssistantText.Field(AssistantText.icon_expiry, "Devolución prevista", AssistantText.Date(pending.ReturnDate.Value)),
            $"{AssistantText.icon_location} Salió de: {AssistantText.Path(pending.Lot.SpacePath)}",
            string.Empty,
            AssistantText.Hint("Se descontó del stock. Cuando te lo devuelvan, escribí «Juan me devolvió el taladro» o /devolver.")
        };
        return Reply(string.Join('\n', lines));
    }

    private AssistantLoanRequest ParseRequest(string text)
    {
        var command = AssistantIntentParser.Parse(text);
        if (command.IsCommand)
        {
            return AssistantLoanPlanner.ParseArgument(command.Argument, Today);
        }

        return AssistantLoanPlanner.TryParse(text, Today, out var request) && request is not null
            ? request
            : AssistantLoanPlanner.ParseArgument(text, Today);
    }

    private static AssistantReply BuildItemSelection(AssistantPendingLoan pending, string query)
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
                AssistantText.Escape(AssistantText.Quantity(match.TotalQuantity, match.Unit)));
            lines.Add($"    {AssistantText.icon_location} {AssistantText.Path(match.LocationPath)}");
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Question("¿Cuál querés prestar?"));
        var buttons = pending.ItemOptions
            .Select((match, index) => AssistantText.Option(
                $"{AssistantText.icon_item} {match.Name} · {match.LocationPath}",
                $"{item_pick_prefix}{pending.Token}:{index}"))
            .Append(CancelButton(pending))
            .ToArray();
        return new AssistantReply(string.Join('\n', lines)) { Buttons = buttons };
    }

    private static AssistantReply BuildLotSelection(AssistantPendingLoan pending)
    {
        var item = pending.Item!;
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_lots, $"«{item.Name}» está en {pending.LotOptions.Count} lugares"),
            string.Empty
        };
        for (var index = 0; index < pending.LotOptions.Count; index++)
        {
            lines.Add($"{index + 1}. {DescribeLot(pending.LotOptions[index], item)}");
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Question("¿De cuál lo prestás?"));
        var buttons = pending.LotOptions
            .Select((lot, index) => AssistantText.Option(
                $"{AssistantText.icon_location} {LastSegment(lot.SpacePath)} · {AssistantText.Quantity(lot.Quantity, item.Unit)}",
                $"{lot_pick_prefix}{pending.Token}:{index}"))
            .Append(CancelButton(pending))
            .ToArray();
        return new AssistantReply(string.Join('\n', lines)) { Buttons = buttons };
    }

    private static AssistantReply BuildQuantityPrompt(AssistantPendingLoan pending, string? notice)
    {
        var item = pending.Item!;
        var available = pending.Lot!.Quantity;
        var lines = new List<string>();
        AddNotice(lines, notice);
        lines.Add(AssistantText.Question($"¿Cuánto de «{item.Name}» prestás?"));
        lines.Add(AssistantText.Field(AssistantText.icon_quantity, "Disponible", AssistantText.Quantity(available, item.Unit)));
        lines.Add(AssistantText.Hint("Elegí una opción o escribí la cantidad."));
        return new AssistantReply(string.Join('\n', lines))
        {
            Buttons =
            [
                AssistantText.Option(AssistantText.Quantity(Math.Min(1m, available), item.Unit), $"{quantity_pick_prefix}{pending.Token}:0"),
                AssistantText.Option($"Todo ({AssistantText.Quantity(available, item.Unit)})", $"{quantity_pick_prefix}{pending.Token}:1"),
                CancelButton(pending)
            ]
        };
    }

    private static AssistantReply BuildContactPrompt(AssistantPendingLoan pending, string? notice)
    {
        var lines = new List<string>();
        AddNotice(lines, notice);
        var requested = pending.Request.ContactName;
        var buttons = new List<AssistantButton>();
        if (!string.IsNullOrWhiteSpace(requested) && pending.ContactOptions.Count > 0)
        {
            lines.Add(AssistantText.Title(AssistantText.icon_contact, $"Hay contactos parecidos a «{requested}»"));
            lines.Add(AssistantText.Question("¿A quién se lo prestás?"));
        }
        else
        {
            lines.Add(AssistantText.Question("¿A quién se lo prestás?"));
        }

        lines.Add(AssistantText.Hint(pending.ContactOptions.Count == 0
            ? "Escribí el nombre; si es nuevo, lo agrego a tus contactos al confirmar."
            : "Elegí un contacto o escribí otro nombre."));

        for (var index = 0; index < pending.ContactOptions.Count; index++)
        {
            buttons.Add(AssistantText.Option(
                $"{AssistantText.icon_contact} {pending.ContactOptions[index].Name}",
                $"{contact_pick_prefix}{pending.Token}:{index}"));
        }

        if (!string.IsNullOrWhiteSpace(requested) && pending.ContactOptions.Count > 0)
        {
            buttons.Add(AssistantText.Option(
                $"{AssistantText.icon_new} Nuevo: {requested}",
                new_contact_prefix + pending.Token));
        }

        buttons.Add(CancelButton(pending));
        return new AssistantReply(string.Join('\n', lines)) { Buttons = buttons };
    }

    private static AssistantReply BuildReturnDatePrompt(AssistantPendingLoan pending, string? notice)
    {
        var lines = new List<string>();
        AddNotice(lines, notice);
        lines.Add(AssistantText.Question("¿Para cuándo te lo devuelven?"));
        lines.Add(AssistantText.Hint("Elegí un plazo o escribí la fecha, por ejemplo 20/12."));
        var buttons = return_date_options
            .Select((option, index) => AssistantText.Option(
                $"{AssistantText.icon_expiry} {option.Label}",
                $"{return_date_pick_prefix}{pending.Token}:{index}"))
            .Append(CancelButton(pending))
            .ToArray();
        return new AssistantReply(string.Join('\n', lines)) { Buttons = buttons };
    }

    private static AssistantReply BuildConfirmation(AssistantPendingLoan pending)
    {
        var item = pending.Item!;
        var contact_value = pending.Contact is null
            ? $"{pending.NewContactName} (contacto nuevo)"
            : pending.Contact.Name;
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_loan, $"¿Prestar «{item.Name}»?"),
            string.Empty,
            AssistantText.Field(AssistantText.icon_contact, "A", contact_value),
            AssistantText.Field(AssistantText.icon_quantity, "Cantidad", AssistantText.Quantity(pending.Quantity!.Value, item.Unit)),
            AssistantText.Field(AssistantText.icon_expiry, "Devolución prevista", AssistantText.Date(pending.ReturnDate!.Value)),
            $"{AssistantText.icon_location} Sale de: {AssistantText.BoldPath(pending.Lot!.SpacePath)}",
            string.Empty,
            AssistantText.Hint("Se descuenta del stock hasta que lo devuelvan.")
        };

        return new AssistantReply(string.Join('\n', lines))
        {
            Buttons =
            [
                AssistantText.Action(AssistantText.confirm_lend_label, confirm_prefix + pending.Token),
                CancelButton(pending),
                AssistantText.Action(AssistantText.change_contact_label, change_contact_prefix + pending.Token),
                AssistantText.Action(AssistantText.change_return_date_label, change_return_date_prefix + pending.Token)
            ]
        };
    }

    private static string DescribeLot(AssistantItemLot lot, AssistantItemMatch item)
    {
        var expiry = lot.ExpiryDate is { } date
            ? $" · {AssistantText.icon_expiry} vence {AssistantText.Date(date)}"
            : string.Empty;
        return $"{AssistantText.BoldPath(lot.SpacePath)} · " +
            $"{AssistantText.Escape(AssistantText.Quantity(lot.Quantity, item.Unit))}{expiry}";
    }

    private static string LastSegment(string path)
    {
        var normalized = path.Replace(" > ", " › ", StringComparison.Ordinal);
        var separator = normalized.LastIndexOf(" › ", StringComparison.Ordinal);
        return separator < 0 ? normalized : normalized[(separator + 3)..];
    }

    private static void AddNotice(List<string> lines, string? notice)
    {
        if (!string.IsNullOrWhiteSpace(notice))
        {
            lines.Add(notice);
            lines.Add(string.Empty);
        }
    }

    private static AssistantButton CancelButton(AssistantPendingLoan pending) =>
        AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token);

    private static bool IsCurrent(AssistantPendingLoan pending, string token) =>
        string.Equals(token, pending.Token, StringComparison.Ordinal);

    private static string BuildNotFoundReply(string query) =>
        $"{AssistantText.Warning($"No encontré «{query}» en el inventario.")}\n" +
        AssistantText.Hint("Probá con otro nombre o buscalo con /buscar.");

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
