using System.Globalization;
using System.Text;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Alta de artículos escrita en el chat. Interpreta «guardá leche en la
/// heladera», muestra una vista previa con nombre, cantidad y destino, y solo
/// escribe después de una confirmación explícita. Luego ofrece completar datos
/// opcionales uno por uno, todos omitibles.
/// </summary>
public sealed class AssistantTextLoadHandler
{
    public const int maximum_recent_destinations = 4;
    public const int maximum_destination_matches = 5;
    public const int maximum_name_length = 200;
    public const int maximum_description_length = 500;
    public const int maximum_brand_length = 100;

    public const string destination_pick_prefix = "tdp:";
    public const string destination_other_prefix = "tdo:";
    public const string destination_change_prefix = "tdc:";
    public const string confirm_prefix = "tok:";
    public const string cancel_prefix = "tno:";
    public const string skip_field_prefix = "tsk:";
    public const string finish_field_prefix = "tfin:";
    public const string category_pick_prefix = "tc:";
    public const string category_page_prefix = "tcp:";
    public const string choice_pick_prefix = "tcf:";
    public const string choice_page_prefix = "tfp:";
    public const string unit_pick_prefix = "tu:";
    public const string rename_prefix = "trn:";
    public const string rename_back_prefix = "trb:";

    /// <summary>
    /// Opciones por página. Categorías, unidades y campos de opción cerrada se
    /// eligen solo con botones; si hay más opciones se pagina en vez de pedir
    /// que se escriban, para no cargar valores inexistentes o mal escritos.
    /// </summary>
    public const int maximum_category_buttons = 8;

    private static readonly (UnitOfMeasure Unit, string Label)[] unit_options =
    [
        (UnitOfMeasure.Unit, "Unidades"),
        (UnitOfMeasure.Kilogram, "Kilos (kg)"),
        (UnitOfMeasure.Gram, "Gramos (g)"),
        (UnitOfMeasure.Liter, "Litros (L)"),
        (UnitOfMeasure.Milliliter, "Mililitros (ml)"),
        (UnitOfMeasure.Package, "Paquetes")
    ];

    public const string start_prompt_text =
        "✍️ <b>¿Qué querés guardar y dónde?</b>\n" +
        "Escribilo en una frase, por ejemplo:\n" +
        "• «Guardá leche en la heladera»\n" +
        "• /nuevo taladro en el placard";

    private const string use_buttons_text =
        "Este dato se elige con los botones para evitar errores de tipeo.";

    private const string saved_prefix = "✅ Dato guardado.";
    private const string skipped_prefix = "⏭️ Dato omitido.";

    private const string finished_text =
        "🏁 <b>Listo, artículo cargado</b>\n" +
        "<i>El resto de los datos lo podés completar desde la app de escritorio.</i>";

    private readonly IAssistantInventory _inventory;
    private readonly IClock _clock;
    private readonly AssistantConversationStore _conversations;

    public AssistantTextLoadHandler(
        IAssistantInventory inventory,
        IClock clock,
        AssistantConversationStore? conversations = null)
    {
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _conversations = conversations ?? new AssistantConversationStore();
    }

    public bool HasPendingOperation(long chat_id)
    {
        if (!_conversations.TryGet(chat_id, out var conversation))
        {
            return false;
        }

        conversation.PruneExpired(_clock.UtcNow);
        return conversation.Pending?.Kind is AssistantPendingKind.TextLoad
            or AssistantPendingKind.OptionalDetails;
    }

    public static bool IsTextCallback(string? callback_data)
    {
        if (string.IsNullOrWhiteSpace(callback_data))
        {
            return false;
        }

        return callback_data.StartsWith(destination_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(destination_other_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(destination_change_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(confirm_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(cancel_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(skip_field_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(finish_field_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(category_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(category_page_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(choice_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(choice_page_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(unit_pick_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(rename_prefix, StringComparison.Ordinal)
            || callback_data.StartsWith(rename_back_prefix, StringComparison.Ordinal);
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> StartFromTextAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token = default)
    {
        var command = AssistantIntentParser.Parse(text);
        AssistantTextLoadRequest? request;
        var parsed = command.IsCommand
            ? AssistantTextLoadPlanner.TryParseCommandArgument(command.Argument, out request)
            : AssistantTextLoadPlanner.TryParse(text, out request);

        if (!parsed || request is null || request.Name.Length == 0)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(start_prompt_text)
            ]);
        }

        var conversation = _conversations.GetOrCreate(chat_id);
        var now = _clock.UtcNow;
        conversation.PruneExpired(now);
        if (conversation.State != AssistantConversationState.Idle)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.OperationInProgress);
        }

        var categories_result = await _inventory.ListCategoriesAsync(cancellation_token);
        if (categories_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(categories_result.Error!);
        }

        var category = SelectDefaultCategory(categories_result.Value!);
        if (category is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NoCategoriesAvailable);
        }

        var name = request.Name.Trim();
        if (name.Length > maximum_name_length)
        {
            name = name[..maximum_name_length].TrimEnd();
        }

        var draft = new AssistantDraftItem(
            name,
            category.Name,
            request.Quantity ?? 1m,
            request.Unit ?? UnitOfMeasure.Unit)
        {
            CategoryId = category.CategoryId,
            QuantityProvided = request.HasQuantity
        };

        var begin_result = conversation.BeginTextLoad(
            draft,
            request.DestinationQuery,
            now);
        if (begin_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(begin_result.Error!);
        }

        var pending = begin_result.Value!;
        if (!string.IsNullOrWhiteSpace(pending.DestinationQuery))
        {
            return await ResolveDestinationQueryAsync(
                conversation,
                pending.DestinationQuery!,
                prefix_message: null,
                cancellation_token);
        }

        return await BuildDestinationPromptAsync(
            conversation,
            pending,
            BuildPreviewIntro(pending.Items[0]),
            cancellation_token);
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> HandlePendingTextAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token = default)
    {
        var now = _clock.UtcNow;
        if (!_conversations.TryGet(chat_id, out var conversation))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NothingPending);
        }

        conversation.PruneExpired(now);
        var pending = conversation.Pending;
        if (pending is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NothingPending);
        }

        if (pending.Kind == AssistantPendingKind.OptionalDetails)
        {
            return await ApplyOptionalFieldAsync(
                conversation,
                text,
                cancellation_token);
        }

        if (pending.Kind != AssistantPendingKind.TextLoad)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NothingPending);
        }

        if (pending.RenamingIndex is not null)
        {
            return ApplyRename(conversation, pending, text);
        }

        if (pending.Step != AssistantPendingStep.ChooseDestination)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(AssistantText.Warning(
                    "Tenés una carga en curso. Respondé con los botones del mensaje anterior o enviá /cancelar."))
            ]);
        }

        var query = (text ?? string.Empty).Trim();
        if (query.Length == 0)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(AssistantText.Question("¿En qué espacio lo guardo?") +
                    "\n" + AssistantText.Hint("Escribí el nombre, por ejemplo: Heladera."))
            ]);
        }

        return await ResolveDestinationQueryAsync(
            conversation,
            query,
            prefix_message: null,
            cancellation_token);
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> HandleCallbackAsync(
        long chat_id,
        string callback_data,
        CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(callback_data))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);
        }

        var conversation = _conversations.GetOrCreate(chat_id);
        var now = _clock.UtcNow;

        if (TryParseIndexedCallback(callback_data, destination_pick_prefix, out var pick_token, out var pick_index))
        {
            return ChooseIndexedDestination(conversation, pick_token, pick_index, now);
        }

        if (TryParseTokenCallback(callback_data, destination_other_prefix, out var other_token))
        {
            return PromptForTypedDestination(conversation, other_token, now);
        }

        if (TryParseTokenCallback(callback_data, destination_change_prefix, out var change_token))
        {
            var reopen_result = conversation.ReopenDestinationSelection(change_token, now);
            if (reopen_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(reopen_result.Error!);
            }

            return await BuildDestinationPromptAsync(
                conversation,
                reopen_result.Value!,
                prefix_message: null,
                cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, rename_prefix, out var rename_token))
        {
            var begin_result = conversation.BeginRename(rename_token, 0, now);
            return begin_result.IsFailure
                ? Result<IReadOnlyList<AssistantReply>>.Failure(begin_result.Error!)
                : Result<IReadOnlyList<AssistantReply>>.Success(BuildRenamePrompt(begin_result.Value!));
        }

        if (TryParseTokenCallback(callback_data, rename_back_prefix, out var back_token))
        {
            var stop_result = conversation.StopRename(back_token, now);
            return stop_result.IsFailure
                ? Result<IReadOnlyList<AssistantReply>>.Failure(stop_result.Error!)
                : Result<IReadOnlyList<AssistantReply>>.Success(BuildConfirmationPreview(stop_result.Value!));
        }

        if (TryParseTokenCallback(callback_data, confirm_prefix, out var confirm_token))
        {
            var confirm_result = conversation.Confirm(confirm_token, now);
            if (confirm_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(confirm_result.Error!);
            }

            return await ExecuteConfirmedAsync(
                conversation,
                confirm_result.Value!,
                cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, skip_field_prefix, out var skip_token))
        {
            return await AdvanceOptionalFieldAsync(
                conversation,
                skip_token,
                skipped_prefix,
                cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, finish_field_prefix, out var finish_token))
        {
            var cancel_result = conversation.Cancel(finish_token, now);
            if (cancel_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(cancel_result.Error!);
            }

            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(finished_text)
            ]);
        }

        if (TryParseIndexedCallback(
            callback_data,
            category_pick_prefix,
            out var category_token,
            out var category_index))
        {
            return await ChooseCategoryAsync(
                conversation,
                category_token,
                category_index,
                now,
                cancellation_token);
        }

        if (TryParseIndexedCallback(
            callback_data,
            category_page_prefix,
            out var category_page_token,
            out var category_page))
        {
            return await ShowOptionPageAsync(
                conversation,
                category_page_token,
                category_page,
                now,
                cancellation_token);
        }

        if (TryParseIndexedCallback(
            callback_data,
            choice_pick_prefix,
            out var choice_token,
            out var choice_index))
        {
            return await ChooseChoiceAsync(
                conversation,
                choice_token,
                choice_index,
                now,
                cancellation_token);
        }

        if (TryParseIndexedCallback(
            callback_data,
            choice_page_prefix,
            out var choice_page_token,
            out var choice_page))
        {
            return await ShowOptionPageAsync(
                conversation,
                choice_page_token,
                choice_page,
                now,
                cancellation_token);
        }

        if (TryParseIndexedCallback(
            callback_data,
            unit_pick_prefix,
            out var unit_token,
            out var unit_index))
        {
            return ChooseUnit(conversation, unit_token, unit_index, now);
        }

        if (TryParseTokenCallback(callback_data, cancel_prefix, out var cancel_token))
        {
            var cancel_result = conversation.Cancel(cancel_token, now);
            if (cancel_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(cancel_result.Error!);
            }

            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(AssistantText.Cancelled("No se guardó ningún cambio."))
            ]);
        }

        return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ResolveDestinationQueryAsync(
        AssistantConversation conversation,
        string query,
        string? prefix_message,
        CancellationToken cancellation_token)
    {
        var pending = conversation.Pending;
        if (pending is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NothingPending);
        }

        var search_result = await _inventory.FindDestinationsAsync(query, cancellation_token);
        if (search_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(search_result.Error!);
        }

        var matches = search_result.Value!;
        if (matches.Count == 0)
        {
            return await BuildDestinationPromptAsync(
                conversation,
                pending,
                AssistantText.Warning(
                    $"No encontré ningún espacio llamado «{query}». Los espacios nuevos se crean desde la app de escritorio."),
                cancellation_token);
        }

        if (matches.Count == 1)
        {
            var choose_result = conversation.ChooseDestination(
                pending.Token,
                matches[0],
                _clock.UtcNow);
            if (choose_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(choose_result.Error!);
            }

            return Result<IReadOnlyList<AssistantReply>>.Success(
                BuildConfirmationPreview(choose_result.Value!));
        }

        var visible = matches.Take(maximum_destination_matches).ToArray();
        var options_result = conversation.SetDestinationOptions(
            pending.Token,
            visible,
            _clock.UtcNow);
        if (options_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(options_result.Error!);
        }

        return Result<IReadOnlyList<AssistantReply>>.Success(
            BuildAmbiguousDestinationsReply(options_result.Value!, query));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> BuildDestinationPromptAsync(
        AssistantConversation conversation,
        AssistantPendingOperation pending,
        string? prefix_message,
        CancellationToken cancellation_token)
    {
        var recent_result = await _inventory.ListRecentDestinationsAsync(
            maximum_recent_destinations,
            cancellation_token);
        if (recent_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(recent_result.Error!);
        }

        var options = OrderDestinations(recent_result.Value!, conversation.LastDestinationId);
        var set_result = conversation.SetDestinationOptions(
            pending.Token,
            options,
            _clock.UtcNow);
        if (set_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(set_result.Error!);
        }

        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(prefix_message))
        {
            lines.Add(prefix_message);
            lines.Add(string.Empty);
        }

        var buttons = new List<AssistantButton>();
        lines.Add(AssistantText.Question("¿En qué espacio lo guardo?"));
        if (options.Count == 0)
        {
            lines.Add("Escribí el nombre del espacio (por ejemplo: Heladera o Alacena).");
            buttons.Add(AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token));
        }
        else
        {
            lines.Add("Elegí uno de los últimos usados o buscá otro.");
            var labels = BuildDistinctDestinationLabels(options);
            for (var index = 0; index < options.Count; index++)
            {
                buttons.Add(AssistantText.Option(
                    $"{AssistantText.icon_location} {labels[index]}",
                    $"{destination_pick_prefix}{pending.Token}:{index}"));
            }

            buttons.Add(AssistantText.Action(AssistantText.search_destination_label, destination_other_prefix + pending.Token));
            buttons.Add(AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token));
        }

        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', lines))
            {
                Buttons = buttons
            }));
    }

    private static Result<IReadOnlyList<AssistantReply>> ChooseIndexedDestination(
        AssistantConversation conversation,
        string token,
        int index,
        DateTimeOffset now)
    {
        conversation.PruneExpired(now);
        var pending = conversation.Pending;
        if (pending is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.NothingPending);
        }

        if (!string.Equals(token, pending.Token, StringComparison.Ordinal))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);
        }

        if (pending.Kind != AssistantPendingKind.TextLoad)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.NothingPending);
        }

        if (index < 0 || index >= pending.DestinationOptions.Count)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);
        }

        var choose_result = conversation.ChooseDestination(
            token,
            pending.DestinationOptions[index],
            now);
        if (choose_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(choose_result.Error!);
        }

        return Result<IReadOnlyList<AssistantReply>>.Success(
            BuildConfirmationPreview(choose_result.Value!));
    }

    private static Result<IReadOnlyList<AssistantReply>> PromptForTypedDestination(
        AssistantConversation conversation,
        string token,
        DateTimeOffset now)
    {
        conversation.PruneExpired(now);
        var pending = conversation.Pending;
        if (pending is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.NothingPending);
        }

        if (!string.Equals(token, pending.Token, StringComparison.Ordinal))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);
        }

        return Result<IReadOnlyList<AssistantReply>>.Success([
            new AssistantReply(
                AssistantText.Question("¿En qué espacio lo guardo?") + "\n" +
                "Escribí el nombre del espacio (por ejemplo: Heladera, Alacena o Estante 2).\n" +
                AssistantText.Hint("Solo busco espacios que ya existen; no se crea ninguno nuevo."))
            {
                Buttons = [AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token)]
            }
        ]);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ExecuteConfirmedAsync(
        AssistantConversation conversation,
        AssistantConfirmedLoad confirmed,
        CancellationToken cancellation_token)
    {
        var item = confirmed.Items[0];
        var create_result = await _inventory.CreateItemAsync(
            new AssistantNewItem(
                item.Name,
                item.CategoryId,
                string.Empty,
                item.Unit,
                0m,
                confirmed.Destination.SpaceId,
                item.Quantity,
                item.ExpiryDate,
                item.Brand,
                item.Barcode,
                item.Attributes),
            cancellation_token);
        if (create_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(create_result.Error!);
        }

        var begin_result = conversation.BeginOptionalDetails(
            create_result.Value!,
            item.Name,
            _clock.UtcNow,
            skipped_fields: item.QuantityProvided ? [AssistantOptionalField.Quantity] : null);
        if (begin_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(BuildSavedLine(item.Name, confirmed.Destination.Path))
            ]);
        }

        var saved_line =
            BuildSavedLine(item.Name, confirmed.Destination.Path) + "\n\n" +
            $"{AssistantText.icon_details} {AssistantText.Bold("Datos opcionales")}\n" +
            AssistantText.Hint("Completalos ahora o tocá «Omitir». Podés terminar cuando quieras.");

        var reply = await BuildOptionalFieldReplyAsync(
            conversation,
            begin_result.Value!,
            saved_line,
            cancellation_token);
        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(reply));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ApplyOptionalFieldAsync(
        AssistantConversation conversation,
        string text,
        CancellationToken cancellation_token)
    {
        var pending = conversation.Pending;
        if (pending?.OptionalField is not { } field || pending.SavedItemId is not { } item_id)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NothingPending);
        }

        var raw = (text ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            var empty_reply = await BuildOptionalFieldReplyAsync(
                conversation,
                pending,
                prefix_message: null,
                cancellation_token);
            return Result<IReadOnlyList<AssistantReply>>.Success(
                AssistantMessageChunker.Split(empty_reply));
        }

        if (IsSkipAnswer(raw))
        {
            return await AdvanceOptionalFieldAsync(
                conversation,
                pending.Token,
                skipped_prefix,
                cancellation_token);
        }

        // Categoría, campos de opción cerrada y unidad no aceptan texto libre:
        // se vuelve a mostrar la misma pregunta con sus botones.
        if (pending.PendingChoiceField is not null
            || field == AssistantOptionalField.Category
            || (field == AssistantOptionalField.Quantity && pending.PendingUnit is null))
        {
            return await AskAgainAsync(
                conversation,
                pending,
                AssistantText.Warning(
                    field == AssistantOptionalField.Quantity && pending.PendingChoiceField is null
                        ? "Primero elegí la unidad con un botón; después escribí solo el número."
                        : use_buttons_text),
                cancellation_token);
        }

        Result? operation_result;
        switch (field)
        {
            case AssistantOptionalField.ExpiryDate:
                if (!TryParseDate(raw, out var expiry_date))
                {
                    return await AskAgainAsync(
                        conversation,
                        pending,
                        AssistantText.Warning("No entendí la fecha. Escribila como día/mes/año, por ejemplo 25/12/2026."),
                        cancellation_token);
                }

                operation_result = await _inventory.SetItemExpiryAsync(
                    item_id,
                    expiry_date,
                    cancellation_token);
                break;
            case AssistantOptionalField.Quantity:
                if (!TryParseDecimal(raw, out var quantity) || quantity <= 0m)
                {
                    return await AskAgainAsync(
                        conversation,
                        pending,
                        AssistantText.Warning("No entendí la cantidad. Escribí solo el número, por ejemplo 2 o 1,5."),
                        cancellation_token);
                }

                operation_result = await _inventory.SetItemQuantityAsync(
                    item_id,
                    quantity,
                    pending.PendingUnit!.Value,
                    cancellation_token);
                break;
            case AssistantOptionalField.Description:
                operation_result = await _inventory.UpdateItemAsync(
                    new AssistantItemUpdate(
                        item_id,
                        Description: Shorten(raw, maximum_description_length)),
                    cancellation_token);
                break;
            case AssistantOptionalField.Brand:
                operation_result = await _inventory.UpdateItemAsync(
                    new AssistantItemUpdate(
                        item_id,
                        Brand: Shorten(raw, maximum_brand_length)),
                    cancellation_token);
                break;
            case AssistantOptionalField.MinimumStock:
                if (!TryParseDecimal(raw, out var minimum_stock))
                {
                    return await AskAgainAsync(
                        conversation,
                        pending,
                        AssistantText.Warning("No entendí el número. Escribí solo la cantidad mínima, por ejemplo 2."),
                        cancellation_token);
                }

                operation_result = await _inventory.UpdateItemAsync(
                    new AssistantItemUpdate(
                        item_id,
                        MinimumStock: minimum_stock),
                    cancellation_token);
                break;
            default:
                return Result<IReadOnlyList<AssistantReply>>.Failure(
                    AssistantErrors.NothingPending);
        }

        if (operation_result.IsFailure)
        {
            return await AskAgainAsync(
                conversation,
                pending,
                AssistantText.Warning(operation_result.Error?.Message ?? "No pude guardar ese dato."),
                cancellation_token);
        }

        return await AdvanceOptionalFieldAsync(
            conversation,
            pending.Token,
            saved_prefix,
            cancellation_token);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> AdvanceOptionalFieldAsync(
        AssistantConversation conversation,
        string token,
        string prefix,
        CancellationToken cancellation_token)
    {
        var advance_result = conversation.CompleteOptionalField(token, _clock.UtcNow);
        if (advance_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(advance_result.Error!);
        }

        var updated = advance_result.Value!;
        if (updated.OptionalField is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply($"{prefix}\n\n{finished_text}")
            ]);
        }

        var reply = await BuildOptionalFieldReplyAsync(
            conversation,
            updated,
            prefix,
            cancellation_token);
        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(reply));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ApplyCategoryOptionAsync(
        AssistantConversation conversation,
        AssistantPendingOperation pending,
        Guid item_id,
        AssistantCategoryOption category,
        CancellationToken cancellation_token)
    {
        var change_result = await _inventory.ChangeItemCategoryAsync(
            item_id,
            category.CategoryId,
            cancellation_token);
        if (change_result.IsFailure)
        {
            return await AskAgainAsync(
                conversation,
                pending,
                AssistantText.Warning(change_result.Error!.Message),
                cancellation_token);
        }

        var choice_fields = category.Fields
            .Where(field => field.DataType == CategoryFieldDataType.Choice
                && field.Options.Count > 0)
            .ToArray();
        if (choice_fields.Length == 0)
        {
            return await AdvanceOptionalFieldAsync(
                conversation,
                pending.Token,
                saved_prefix,
                cancellation_token);
        }

        var begin_result = conversation.BeginChoiceFields(
            pending.Token,
            choice_fields,
            _clock.UtcNow);
        if (begin_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                begin_result.Error!);
        }

        var fields_reply = await BuildOptionalFieldReplyAsync(
            conversation,
            begin_result.Value!,
            saved_prefix,
            cancellation_token);
        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(fields_reply));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ApplyChoiceFieldAsync(
        AssistantConversation conversation,
        AssistantPendingOperation pending,
        AssistantCategoryField field,
        string raw,
        CancellationToken cancellation_token)
    {
        if (pending.SavedItemId is not { } item_id)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NothingPending);
        }

        var value = Shorten(raw, 200);
        var update_result = await _inventory.UpdateItemAsync(
            new AssistantItemUpdate(
                item_id,
                ExtraData: new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase)
                {
                    [field.Key] = value
                }),
            cancellation_token);
        if (update_result.IsFailure)
        {
            return await AskAgainAsync(
                conversation,
                pending,
                AssistantText.Warning(update_result.Error!.Message),
                cancellation_token);
        }

        var complete_result = conversation.CompleteChoiceField(
            pending.Token,
            _clock.UtcNow);
        if (complete_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                complete_result.Error!);
        }

        var updated = complete_result.Value!;
        if (updated.PendingChoiceField is not null)
        {
            var next_reply = await BuildOptionalFieldReplyAsync(
                conversation,
                updated,
                saved_prefix,
                cancellation_token);
            return Result<IReadOnlyList<AssistantReply>>.Success(
                AssistantMessageChunker.Split(next_reply));
        }

        return await AdvanceOptionalFieldAsync(
            conversation,
            pending.Token,
            saved_prefix,
            cancellation_token);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ChooseCategoryAsync(
        AssistantConversation conversation,
        string token,
        int index,
        DateTimeOffset now,
        CancellationToken cancellation_token)
    {
        conversation.PruneExpired(now);
        var pending = conversation.Pending;
        if (pending is null
            || pending.Kind != AssistantPendingKind.OptionalDetails
            || !string.Equals(token, pending.Token, StringComparison.Ordinal))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.InvalidToken);
        }

        if (pending.OptionalField != AssistantOptionalField.Category
            || pending.PendingChoiceField is not null
            || pending.SavedItemId is not { } item_id
            || index < 0
            || index >= pending.CategoryOptions.Count)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.InvalidToken);
        }

        return await ApplyCategoryOptionAsync(
            conversation,
            pending,
            item_id,
            pending.CategoryOptions[index],
            cancellation_token);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ChooseChoiceAsync(
        AssistantConversation conversation,
        string token,
        int index,
        DateTimeOffset now,
        CancellationToken cancellation_token)
    {
        conversation.PruneExpired(now);
        var pending = conversation.Pending;
        if (pending is null
            || pending.Kind != AssistantPendingKind.OptionalDetails
            || !string.Equals(token, pending.Token, StringComparison.Ordinal)
            || pending.PendingChoiceField is not { } field
            || index < 0
            || index >= field.Options.Count)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.InvalidToken);
        }

        return await ApplyChoiceFieldAsync(
            conversation,
            pending,
            field,
            field.Options[index],
            cancellation_token);
    }

    private Result<IReadOnlyList<AssistantReply>> ChooseUnit(
        AssistantConversation conversation,
        string token,
        int index,
        DateTimeOffset now)
    {
        conversation.PruneExpired(now);
        var pending = conversation.Pending;
        if (pending is null
            || pending.Kind != AssistantPendingKind.OptionalDetails
            || !string.Equals(token, pending.Token, StringComparison.Ordinal)
            || pending.OptionalField != AssistantOptionalField.Quantity
            || pending.PendingChoiceField is not null
            || index < 0
            || index >= unit_options.Length)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.InvalidToken);
        }

        var set_result = conversation.SetPendingUnit(
            token,
            unit_options[index].Unit,
            now);
        if (set_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                set_result.Error!);
        }

        return Result<IReadOnlyList<AssistantReply>>.Success([
            new AssistantReply(
                AssistantText.Field(AssistantText.icon_quantity, "Unidad", unit_options[index].Label) + "\n\n" +
                AssistantText.Question("¿Cuánto hay?") + "\n" +
                AssistantText.Hint("Escribí solo el número, por ejemplo 2 o 1,5."))
            {
                Buttons =
                [
                    AssistantText.Action(AssistantText.skip_label, skip_field_prefix + token),
                    AssistantText.Action(AssistantText.finish_label, finish_field_prefix + token)
                ]
            }
        ]);
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ShowOptionPageAsync(
        AssistantConversation conversation,
        string token,
        int page,
        DateTimeOffset now,
        CancellationToken cancellation_token)
    {
        conversation.PruneExpired(now);
        var pending = conversation.Pending;
        if (pending is null
            || pending.Kind != AssistantPendingKind.OptionalDetails
            || !string.Equals(token, pending.Token, StringComparison.Ordinal)
            || page < 0)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.InvalidToken);
        }

        var reply = await BuildOptionalFieldReplyAsync(
            conversation,
            pending,
            prefix_message: null,
            cancellation_token,
            page);
        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(reply));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> AskAgainAsync(
        AssistantConversation conversation,
        AssistantPendingOperation pending,
        string message,
        CancellationToken cancellation_token)
    {
        var reply = await BuildOptionalFieldReplyAsync(
            conversation,
            pending,
            message,
            cancellation_token);
        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(reply));
    }

    /// <summary>
    /// Arma la pregunta del dato opcional en curso. Los datos cerrados
    /// (categoría, campos de opción y unidad) se responden solo con botones;
    /// las opciones repetidas se muestran una sola vez y, si no entran en una
    /// página, se agregan botones para navegar.
    /// </summary>
    private async Task<AssistantReply> BuildOptionalFieldReplyAsync(
        AssistantConversation conversation,
        AssistantPendingOperation pending,
        string? prefix_message,
        CancellationToken cancellation_token,
        int page = 0)
    {
        var token = pending.Token;
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(prefix_message))
        {
            lines.Add(prefix_message);
            lines.Add(string.Empty);
        }

        var buttons = new List<AssistantButton>();
        if (pending.PendingChoiceField is { } choice_field)
        {
            lines.Add(AssistantText.Question($"{choice_field.Label}: elegí una opción"));
            var choices = DistinctOptions(choice_field.Options, option => option);
            AddPagedOptions(
                lines,
                buttons,
                choices,
                page,
                option => option.Value,
                index => $"{choice_pick_prefix}{token}:{index}",
                target_page => $"{choice_page_prefix}{token}:{target_page}");
        }
        else if (pending.OptionalField == AssistantOptionalField.Category)
        {
            var categories_result = await _inventory.ListCategoriesAsync(
                cancellation_token);
            if (categories_result.IsSuccess
                && categories_result.Value!.Count > 0)
            {
                var set_result = conversation.SetCategoryOptions(
                    token,
                    categories_result.Value!,
                    _clock.UtcNow);
                if (set_result.IsSuccess)
                {
                    pending = set_result.Value!;
                }

                lines.Add(AssistantText.Question("¿Qué categoría tiene?"));
                var categories = DistinctOptions(pending.CategoryOptions, category => category.Name);
                AddPagedOptions(
                    lines,
                    buttons,
                    categories,
                    page,
                    option => $"{AssistantText.icon_category} {option.Value.Name}",
                    index => $"{category_pick_prefix}{token}:{index}",
                    target_page => $"{category_page_prefix}{token}:{target_page}");
            }
            else
            {
                lines.Add(AssistantText.Warning(
                    "No hay categorías para elegir. Se mantiene la categoría actual."));
            }
        }
        else if (pending.OptionalField == AssistantOptionalField.Quantity)
        {
            lines.Add(AssistantText.Question("¿En qué unidad se mide?"));
            lines.Add(AssistantText.Hint("Elegí la unidad y después escribí la cantidad."));
            for (var index = 0; index < unit_options.Length; index++)
            {
                buttons.Add(AssistantText.Action(
                    unit_options[index].Label,
                    $"{unit_pick_prefix}{token}:{index}"));
            }
        }
        else
        {
            lines.Add(FieldQuestion(pending.OptionalField));
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Hint("«Omitir» pasa al siguiente dato; «Terminar» deja el artículo como está."));
        buttons.Add(AssistantText.Action(AssistantText.skip_label, skip_field_prefix + token));
        buttons.Add(AssistantText.Action(AssistantText.finish_label, finish_field_prefix + token));

        return new AssistantReply(string.Join('\n', lines))
        {
            Buttons = buttons
        };
    }

    /// <summary>
    /// Conserva la primera aparición de cada nombre (sin distinguir mayúsculas
    /// ni tildes) junto con su índice original, que es el que viaja en el botón.
    /// </summary>
    private static IReadOnlyList<(int Index, T Value)> DistinctOptions<T>(
        IReadOnlyList<T> options,
        Func<T, string> name_selector)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var distinct = new List<(int Index, T Value)>(options.Count);
        for (var index = 0; index < options.Count; index++)
        {
            var name = name_selector(options[index]);
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(NormalizeComparison(name)))
            {
                continue;
            }

            distinct.Add((index, options[index]));
        }

        return distinct;
    }

    private static void AddPagedOptions<T>(
        List<string> lines,
        List<AssistantButton> buttons,
        IReadOnlyList<(int Index, T Value)> options,
        int page,
        Func<(int Index, T Value), string> label_selector,
        Func<int, string> pick_callback,
        Func<int, string> page_callback)
    {
        var page_count = Math.Max(1, (options.Count + maximum_category_buttons - 1) / maximum_category_buttons);
        var current_page = Math.Clamp(page, 0, page_count - 1);
        var visible = options
            .Skip(current_page * maximum_category_buttons)
            .Take(maximum_category_buttons);
        foreach (var option in visible)
        {
            buttons.Add(AssistantText.Option(label_selector(option), pick_callback(option.Index)));
        }

        if (page_count <= 1)
        {
            return;
        }

        lines.Add(AssistantText.Hint($"Página {current_page + 1} de {page_count}."));
        if (current_page > 0)
        {
            buttons.Add(AssistantText.Action(AssistantText.previous_page_label, page_callback(current_page - 1)));
        }

        if (current_page < page_count - 1)
        {
            buttons.Add(AssistantText.Action(AssistantText.next_page_label, page_callback(current_page + 1)));
        }
    }

    private static IReadOnlyList<AssistantReply> BuildConfirmationPreview(
        AssistantPendingOperation pending)
    {
        var item = pending.Items[0];
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_item, "Revisá antes de guardar"),
            string.Empty,
            $"{AssistantText.icon_new} {AssistantText.Bold(item.Name)}",
            $"{AssistantText.icon_location} Destino: {AssistantText.BoldPath(pending.Destination!.Path)}",
            AssistantText.Field(AssistantText.icon_quantity, "Cantidad", FormatQuantity(item.Quantity, item.Unit)),
            AssistantText.Field(AssistantText.icon_category, "Categoría", item.CategoryName)
        };

        if (!string.IsNullOrWhiteSpace(item.Brand))
        {
            lines.Add(AssistantText.Field(AssistantText.icon_brand, "Marca", item.Brand));
        }

        if (item.ExpiryDate is { } expiry)
        {
            lines.Add(AssistantText.Field(AssistantText.icon_expiry, "Vence", AssistantText.Date(expiry)));
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Question("¿Guardo este artículo?"));
        lines.Add(AssistantText.Hint("Después vas a poder ajustar cantidad, categoría y otros datos."));

        return AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', lines))
        {
            Buttons =
            [
                AssistantText.Action(AssistantText.save_label, confirm_prefix + pending.Token),
                AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token),
                AssistantText.Option(AssistantText.rename_label, rename_prefix + pending.Token),
                AssistantText.Option(AssistantText.change_destination_label, destination_change_prefix + pending.Token)
            ]
        });
    }

    private static IReadOnlyList<AssistantReply> BuildRenamePrompt(AssistantPendingOperation pending) =>
    [
        new AssistantReply(
            AssistantText.Title(AssistantText.icon_rename, "Cambiar nombre") + "\n" +
            $"Ahora se llama {AssistantText.Bold(pending.Items[0].Name)}.\n" +
            AssistantText.Question("¿Cómo querés que se llame?") + "\n" +
            AssistantText.Hint("Escribí el nombre nuevo en un mensaje."))
        {
            Buttons = [AssistantText.Action(AssistantText.back_label, rename_back_prefix + pending.Token)]
        }
    ];

    private Result<IReadOnlyList<AssistantReply>> ApplyRename(
        AssistantConversation conversation,
        AssistantPendingOperation pending,
        string text)
    {
        var old_name = pending.Items[0].Name;
        var rename_result = conversation.RenameItem(pending.Token, text, _clock.UtcNow);
        if (rename_result.IsFailure)
        {
            if (rename_result.Error!.Code != AssistantErrors.InvalidItemName.Code)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(rename_result.Error);
            }

            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(AssistantText.Warning(rename_result.Error.Message) + "\n" +
                    AssistantText.Hint("Escribí el nombre nuevo en un mensaje."))
                {
                    Buttons = [AssistantText.Action(AssistantText.back_label, rename_back_prefix + pending.Token)]
                }
            ]);
        }

        var updated = rename_result.Value!;
        var replies = new List<AssistantReply>
        {
            new(AssistantText.Done($"Cambié «{old_name}» por «{updated.Items[0].Name}»"))
        };
        replies.AddRange(BuildConfirmationPreview(updated));
        return Result<IReadOnlyList<AssistantReply>>.Success(replies);
    }

    private static IReadOnlyList<AssistantReply> BuildAmbiguousDestinationsReply(
        AssistantPendingOperation pending,
        string query)
    {
        var lines = new List<string>
        {
            AssistantText.Title(
                AssistantText.icon_search,
                $"Hay {pending.DestinationOptions.Count} espacios que coinciden con «{query}»"),
            string.Empty
        };
        for (var index = 0; index < pending.DestinationOptions.Count; index++)
        {
            lines.Add($"{index + 1}. {AssistantText.Path(pending.DestinationOptions[index].Path)}");
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Question("¿Cuál es?"));
        var labels = BuildDistinctDestinationLabels(pending.DestinationOptions);
        var buttons = new List<AssistantButton>(pending.DestinationOptions.Count + 2);
        for (var index = 0; index < pending.DestinationOptions.Count; index++)
        {
            buttons.Add(AssistantText.Option(
                $"{AssistantText.icon_location} {labels[index]}",
                $"{destination_pick_prefix}{pending.Token}:{index}"));
        }

        buttons.Add(AssistantText.Action(AssistantText.search_destination_label, destination_other_prefix + pending.Token));
        buttons.Add(AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token));

        return AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', lines))
        {
            Buttons = buttons
        });
    }

    private static string BuildPreviewIntro(AssistantDraftItem item) =>
        $"{AssistantText.icon_new} Voy a cargar {AssistantText.Bold(item.Name)}.";

    private static string BuildSavedLine(string item_name, string destination_path) =>
        $"{AssistantText.Done($"Guardé «{item_name}»")}\n" +
        $"{AssistantText.icon_location} En {AssistantText.BoldPath(destination_path)}";

    private static string FieldQuestion(AssistantOptionalField? field) =>
        field switch
        {
            AssistantOptionalField.ExpiryDate =>
                $"{AssistantText.Question("¿Cuándo vence?")}\n{AssistantText.Hint("Escribí la fecha como 25/12/2026.")}",
            AssistantOptionalField.Description =>
                $"{AssistantText.Question("¿Querés agregar una descripción?")}\n{AssistantText.Hint("Escribila en un mensaje.")}",
            AssistantOptionalField.Brand =>
                $"{AssistantText.Question("¿De qué marca es?")}\n{AssistantText.Hint("Escribí la marca, por ejemplo: La Serenísima.")}",
            AssistantOptionalField.MinimumStock =>
                $"{AssistantText.Question("¿Cuál es el stock mínimo?")}\n{AssistantText.Hint("Te aviso cuando quede menos que este número.")}",
            _ => AssistantText.Question("¿Querés completar este dato?")
        };

    internal static AssistantCategoryOption? SelectDefaultCategory(
        IReadOnlyList<AssistantCategoryOption> categories)
    {
        if (categories.Count == 0)
        {
            return null;
        }

        string[] preferred = ["comida", "alimento", "despensa", "almacen"];
        foreach (var keyword in preferred)
        {
            var match = categories.FirstOrDefault(category =>
                NormalizeComparison(category.Name).Contains(keyword, StringComparison.Ordinal));
            if (match is not null)
            {
                return match;
            }
        }

        return categories[0];
    }

    private static bool IsSkipAnswer(string text) =>
        NormalizeComparison(text) is "omitir" or "omito" or "ninguno" or "ninguna"
            or "sin dato" or "no" or "no se" or "no aplica";

    private static bool TryParseDate(string text, out DateOnly date)
    {
        date = default;
        var formats = new[]
        {
            "dd/MM/yyyy",
            "d/M/yyyy",
            "dd-MM-yyyy",
            "d-M-yyyy",
            "yyyy-MM-dd"
        };

        return DateOnly.TryParseExact(
            text.Trim(),
            formats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);
    }

    private static bool TryParseDecimal(string text, out decimal value)
    {
        var normalized = text.Trim().Replace(',', '.');
        return decimal.TryParse(
            normalized,
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out value);
    }

    private static IReadOnlyList<AssistantDestination> OrderDestinations(
        IReadOnlyList<AssistantDestination> destinations,
        Guid? last_destination_id)
    {
        if (last_destination_id is not { } preferred_id || destinations.Count <= 1)
        {
            return destinations;
        }

        var preferred = destinations.FirstOrDefault(destination => destination.SpaceId == preferred_id);
        return preferred is null
            ? destinations
            : [preferred, .. destinations.Where(destination => destination.SpaceId != preferred_id)];
    }

    private static IReadOnlyList<string> BuildDistinctDestinationLabels(
        IReadOnlyList<AssistantDestination> destinations)
    {
        var duplicate_names = destinations
            .GroupBy(destination => destination.Name, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return destinations
            .Select(destination => Shorten(
                duplicate_names.Contains(destination.Name)
                    ? destination.Path
                    : destination.Name,
                40))
            .ToArray();
    }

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

    private static string UnitLabel(UnitOfMeasure unit) =>
        unit switch
        {
            UnitOfMeasure.Unit => "unidad",
            UnitOfMeasure.Kilogram => "kg",
            UnitOfMeasure.Gram => "g",
            UnitOfMeasure.Liter => "L",
            UnitOfMeasure.Milliliter => "ml",
            UnitOfMeasure.Package => "paquete",
            _ => unit.ToString()
        };

    private static string Shorten(string value, int maximum_length)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= maximum_length
            ? trimmed
            : trimmed[..maximum_length].TrimEnd();
    }

    private static string NormalizeComparison(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
