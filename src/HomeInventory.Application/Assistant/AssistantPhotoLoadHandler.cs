using System.Globalization;
using System.Text;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Gestiona el flujo de alta desde foto (CU-81, CU-82 y CU-83): descarga y
/// sanea la imagen en memoria, valida los candidatos del modelo, detecta
/// duplicados, resuelve el destino, muestra una vista previa y escribe recién
/// tras una confirmación explícita.
/// </summary>
public sealed class AssistantPhotoLoadHandler
{
    public const int maximum_photo_bytes = 20 * 1024 * 1024;
    public const int maximum_recent_destinations = 4;
    public const int maximum_destination_matches = 5;

    public const string duplicate_add_prefix = "da:";
    public const string duplicate_new_prefix = "dn:";
    public const string duplicate_skip_prefix = "ds:";
    public const string destination_pick_prefix = "dp:";
    public const string destination_other_prefix = "do:";
    public const string destination_change_prefix = "dc:";
    public const string confirm_prefix = "ok:";
    public const string cancel_prefix = "no:";
    public const string rename_prefix = "rn:";
    public const string rename_item_prefix = "ri:";
    public const string rename_back_prefix = "rb:";
    public const string item_destinations_prefix = "ia:";
    public const string item_destination_pick_prefix = "ip:";
    public const string item_destination_existing_prefix = "ie:";
    public const string item_destination_search_prefix = "is:";
    public const int maximum_item_destination_options = 5;
    public const string cropped_photo_note = "foto recortada";
    public const string whole_photo_note = "foto completa (no se detectó el recuadro)";

    public const string load_prompt_text =
        "📸 <b>Mandame la foto</b>\n" +
        "Puede ser del artículo, de la etiqueta o de toda la compra.\n" +
        "\n" +
        "💡 <i>Si la etiqueta es chica, enviala como archivo para que no pierda calidad.</i>\n" +
        "<i>" + AssistantText.cancel_hint + "</i>";

    private readonly ITelegramGateway _gateway;
    private readonly IAssistantPhotoSanitizer _sanitizer;
    private readonly IAssistantModel _model;
    private readonly IAssistantInventory _inventory;
    private readonly IClock _clock;
    private readonly AssistantConversationStore _conversations;

    public AssistantPhotoLoadHandler(
        ITelegramGateway gateway,
        IAssistantPhotoSanitizer sanitizer,
        IAssistantModel model,
        IAssistantInventory inventory,
        IClock clock,
        AssistantConversationStore? conversations = null)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _sanitizer = sanitizer ?? throw new ArgumentNullException(nameof(sanitizer));
        _model = model ?? throw new ArgumentNullException(nameof(model));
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
        return conversation.Pending?.Kind == AssistantPendingKind.PhotoLoad;
    }

    public async Task<Result<IReadOnlyList<AssistantReply>>> StartFromPhotoAsync(
        long chat_id,
        AssistantPhoto photo,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(photo);

        var conversation = _conversations.GetOrCreate(chat_id);
        var now = _clock.UtcNow;
        conversation.PruneExpired(now);
        if (conversation.State != AssistantConversationState.Idle)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.OperationInProgress);
        }

        if (photo.FileSizeBytes > maximum_photo_bytes)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantModelErrors.PhotoTooLarge);
        }

        if (!string.IsNullOrWhiteSpace(photo.MimeType)
            && !photo.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantModelErrors.PhotoUnsupported);
        }

        AssistantPhotoContent? raw_photo = null;
        AssistantPhotoContent? sanitized_photo = null;
        Result<AssistantPhotoAnalysis> analysis_result;
        var keep_photo = false;

        try
        {
            var download_result = await _gateway.DownloadPhotoAsync(
                photo.FileId,
                cancellation_token);
            if (download_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(download_result.Error!);
            }

            raw_photo = download_result.Value!;
            var sanitize_result = _sanitizer.Sanitize(raw_photo);
            if (sanitize_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(sanitize_result.Error!);
            }

            sanitized_photo = sanitize_result.Value!;
            analysis_result = await _model.AnalyzePhotoAsync(
                sanitized_photo,
                cancellation_token);
            if (analysis_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(analysis_result.Error!);
            }

            var started = await BeginPhotoLoadAsync(
                conversation,
                analysis_result.Value!,
                sanitized_photo,
                cancellation_token);
            // Solo se conserva si quedó guardada en la carga pendiente.
            keep_photo = ReferenceEquals(conversation.Pending?.Photo, sanitized_photo);
            return started;
        }
        finally
        {
            ClearBytes(raw_photo?.JpegBytes);
            if (!keep_photo)
            {
                ClearBytes(sanitized_photo?.JpegBytes);
            }
        }
    }

    /// <summary>
    /// Valida los candidatos y abre la carga pendiente. La foto saneada solo se
    /// conserva (para recortar cada artículo al guardar) si la carga quedó abierta.
    /// </summary>
    private async Task<Result<IReadOnlyList<AssistantReply>>> BeginPhotoLoadAsync(
        AssistantConversation conversation,
        AssistantPhotoAnalysis analysis,
        AssistantPhotoContent sanitized_photo,
        CancellationToken cancellation_token)
    {
        var analysis_result = Result<AssistantPhotoAnalysis>.Success(analysis);

        var categories_result = await _inventory.ListCategoriesAsync(cancellation_token);
        if (categories_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(categories_result.Error!);
        }

        var validated_result = AssistantCandidateValidator.Validate(
            analysis_result.Value!,
            categories_result.Value!);
        if (validated_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(validated_result.Error!);
        }

        var drafts = validated_result.Value!;
        if (drafts.Count == 0)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(
                    AssistantText.Title(AssistantText.icon_photo, "No reconocí artículos en la foto") +
                    "\nProbá con otra foto: más cerca, con buena luz y sin objetos tapando la etiqueta.")
            ]);
        }

        var enriched_result = await AttachDuplicatesAsync(drafts, cancellation_token);
        if (enriched_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(enriched_result.Error!);
        }

        var begin_result = conversation.BeginLoad(
            enriched_result.Value!,
            _clock.UtcNow,
            photo: sanitized_photo);
        if (begin_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(begin_result.Error!);
        }

        var pending = begin_result.Value!;
        if (pending.Step == AssistantPendingStep.ResolveDuplicates)
        {
            var duplicate_index = pending.NextDuplicateIndex()!.Value;
            return Result<IReadOnlyList<AssistantReply>>.Success(
                BuildDuplicatePrompt(pending, duplicate_index, include_intro: true));
        }

        return await ContinueToDestinationAsync(
            conversation,
            pending,
            BuildDetectedSummary(pending),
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

        if (pending.Kind != AssistantPendingKind.PhotoLoad)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NothingPending);
        }

        if (pending.RenamingIndex is not null)
        {
            return ApplyRename(conversation, pending, text);
        }

        if (pending.Step is not (AssistantPendingStep.ChooseDestination or AssistantPendingStep.ChooseItemDestination))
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

        return await ResolveTypedDestinationAsync(conversation, pending, query, cancellation_token);
    }

    /// <summary>
    /// Carga varios artículos escritos o dictados («guardá leche, arroz y
    /// fideos en la alacena») con el mismo flujo que la foto: duplicados,
    /// lugar común o de cada uno, vista previa y confirmación.
    /// </summary>
    public async Task<Result<IReadOnlyList<AssistantReply>>> StartFromTextItemsAsync(
        long chat_id,
        IReadOnlyList<AssistantTextLoadRequest> requests,
        CancellationToken cancellation_token = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var conversation = _conversations.GetOrCreate(chat_id);
        conversation.PruneExpired(_clock.UtcNow);
        if (conversation.State != AssistantConversationState.Idle)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.OperationInProgress);
        }

        var categories_result = await _inventory.ListCategoriesAsync(cancellation_token);
        if (categories_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(categories_result.Error!);
        }

        var category = AssistantTextLoadHandler.SelectDefaultCategory(categories_result.Value!);
        if (category is null)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.NoCategoriesAvailable);
        }

        var drafts = requests
            .Select(request => new AssistantDraftItem(
                Shorten(request.Name.Trim(), AssistantTextLoadHandler.maximum_name_length),
                category.Name,
                request.Quantity ?? 1m,
                request.Unit ?? UnitOfMeasure.Unit)
            {
                CategoryId = category.CategoryId,
                QuantityProvided = request.HasQuantity
            })
            .ToArray();

        var enriched_result = await AttachDuplicatesAsync(drafts, cancellation_token);
        if (enriched_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(enriched_result.Error!);
        }

        var begin_result = conversation.BeginLoad(
            enriched_result.Value!,
            _clock.UtcNow,
            destination_query: requests.Select(request => request.DestinationQuery).FirstOrDefault(query => query is not null),
            is_written_list: true);
        if (begin_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(begin_result.Error!);
        }

        var pending = begin_result.Value!;
        if (pending.Step == AssistantPendingStep.ResolveDuplicates)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success(
                BuildDuplicatePrompt(pending, pending.NextDuplicateIndex()!.Value, include_intro: true));
        }

        return await ContinueToDestinationAsync(
            conversation,
            pending,
            BuildDetectedSummary(pending),
            cancellation_token);
    }

    /// <summary>
    /// Después de los duplicados: si todo se suma a artículos con lugar, va
    /// junto a ellos; si el pedido nombró un lugar, se busca; si no, se pregunta.
    /// </summary>
    private async Task<Result<IReadOnlyList<AssistantReply>>> ContinueToDestinationAsync(
        AssistantConversation conversation,
        AssistantPendingOperation pending,
        string prefix_message,
        CancellationToken cancellation_token)
    {
        if (string.IsNullOrWhiteSpace(pending.DestinationQuery)
            && AssistantConversation.CanUseExistingLocations(pending))
        {
            var existing_result = conversation.UseExistingLocations(pending.Token, _clock.UtcNow);
            if (existing_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(existing_result.Error!);
            }

            return Result<IReadOnlyList<AssistantReply>>.Success(
                BuildConfirmationPreview(existing_result.Value!));
        }

        if (!string.IsNullOrWhiteSpace(pending.DestinationQuery))
        {
            var replies = new List<AssistantReply> { new(prefix_message) };
            var resolved = await ResolveTypedDestinationAsync(
                conversation,
                pending,
                pending.DestinationQuery!,
                cancellation_token);
            if (resolved.IsFailure)
            {
                return resolved;
            }

            replies.AddRange(resolved.Value!);
            return Result<IReadOnlyList<AssistantReply>>.Success(replies);
        }

        return await BuildDestinationPromptAsync(
            conversation,
            pending,
            prefix_message,
            cancellation_token);
    }

    /// <summary>
    /// Busca el espacio escrito. Sirve tanto para el lugar común como para el
    /// lugar del artículo que se está ubicando.
    /// </summary>
    private async Task<Result<IReadOnlyList<AssistantReply>>> ResolveTypedDestinationAsync(
        AssistantConversation conversation,
        AssistantPendingOperation pending,
        string query,
        CancellationToken cancellation_token)
    {
        var for_item = pending.Step == AssistantPendingStep.ChooseItemDestination;
        var search_result = await _inventory.FindDestinationsAsync(query, cancellation_token);
        if (search_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(search_result.Error!);
        }

        var matches = search_result.Value!;
        if (matches.Count == 0)
        {
            var warning = AssistantText.Warning(
                $"No encontré ningún espacio llamado «{query}». Los espacios nuevos se crean desde la app de escritorio.");
            return for_item
                ? await BuildItemDestinationPromptAsync(conversation, pending, warning, cancellation_token)
                : await BuildDestinationPromptAsync(conversation, pending, warning, cancellation_token);
        }

        if (matches.Count == 1)
        {
            if (for_item)
            {
                return await ChooseItemDestinationAsync(conversation, pending.Token, matches[0], cancellation_token);
            }

            var choose_result = conversation.ChooseDestination(pending.Token, matches[0], _clock.UtcNow);
            return choose_result.IsFailure
                ? Result<IReadOnlyList<AssistantReply>>.Failure(choose_result.Error!)
                : Result<IReadOnlyList<AssistantReply>>.Success(BuildConfirmationPreview(choose_result.Value!));
        }

        var options_result = conversation.SetDestinationOptions(
            pending.Token,
            matches.Take(maximum_destination_matches).ToArray(),
            _clock.UtcNow);
        if (options_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(options_result.Error!);
        }

        return Result<IReadOnlyList<AssistantReply>>.Success(
            BuildAmbiguousDestinationsReply(
                options_result.Value!,
                query,
                for_item ? item_destination_pick_prefix : destination_pick_prefix));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ChooseItemDestinationAsync(
        AssistantConversation conversation,
        string token,
        AssistantDestination destination,
        CancellationToken cancellation_token)
    {
        var item_index = conversation.Pending?.DestinationItemIndex;
        var choose_result = conversation.ChooseItemDestination(token, destination, _clock.UtcNow);
        if (choose_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(choose_result.Error!);
        }

        var updated = choose_result.Value!;
        if (updated.Step != AssistantPendingStep.ChooseItemDestination)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success(BuildConfirmationPreview(updated));
        }

        var item_name = item_index is { } index ? updated.Items[index].Name : string.Empty;
        return await BuildItemDestinationPromptAsync(
            conversation,
            updated,
            $"{AssistantText.icon_success} {AssistantText.Bold(item_name)} → {AssistantText.Path(destination.Path)}",
            cancellation_token);
    }

    /// <summary>
    /// Pregunta el lugar del artículo actual: junto al existente (si se suma a
    /// uno), los lugares ya elegidos en esta carga, los últimos usados o buscar.
    /// </summary>
    private async Task<Result<IReadOnlyList<AssistantReply>>> BuildItemDestinationPromptAsync(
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

        var index = pending.DestinationItemIndex!.Value;
        var item = pending.Items[index];
        var existing = item.IsAddition ? item.Duplicate!.Location : null;
        var chosen = pending.Items
            .Select(entry => entry.Destination)
            .OfType<AssistantDestination>();
        var options = chosen
            .Concat(OrderDestinations(recent_result.Value!, conversation.LastDestinationId))
            .Where(option => existing is null || option.SpaceId != existing.SpaceId)
            .DistinctBy(option => option.SpaceId)
            .Take(maximum_item_destination_options)
            .ToArray();
        var set_result = conversation.SetDestinationOptions(pending.Token, options, _clock.UtcNow);
        if (set_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(set_result.Error!);
        }

        var active = pending.ActiveItems;
        var position = active.ToList().FindIndex(entry => ReferenceEquals(entry, item)) + 1;
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(prefix_message))
        {
            lines.Add(prefix_message);
            lines.Add(string.Empty);
        }

        lines.Add(AssistantText.Title(
            AssistantText.icon_location,
            $"Lugar de cada artículo ({position} de {active.Count})"));
        lines.Add(
            $"{AssistantText.icon_item} {AssistantText.Bold(item.Name)} — " +
            AssistantText.Escape(FormatQuantity(item.Quantity, item.Unit)));
        if (existing is not null)
        {
            lines.Add(AssistantText.Hint($"Ya tenés «{item.Duplicate!.Name}» en {existing.Path}."));
        }

        lines.Add(AssistantText.Question("¿Dónde lo guardo?"));

        var buttons = new List<AssistantButton>();
        if (existing is not null)
        {
            buttons.Add(AssistantText.Action(
                $"{AssistantText.with_existing_label}: {Shorten(existing.Name, 30)}",
                item_destination_existing_prefix + pending.Token));
        }

        var labels = BuildDistinctDestinationLabels(options);
        for (var option_index = 0; option_index < options.Length; option_index++)
        {
            buttons.Add(AssistantText.Option(
                $"{AssistantText.icon_location} {labels[option_index]}",
                $"{item_destination_pick_prefix}{pending.Token}:{option_index}"));
        }

        buttons.Add(AssistantText.Action(AssistantText.search_destination_label, item_destination_search_prefix + pending.Token));
        buttons.Add(AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token));

        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', lines))
            {
                Buttons = buttons
            }));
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

        var pending = conversation.Pending;
        if (pending is not null && pending.Kind != AssistantPendingKind.PhotoLoad)
        {
            // Los botones de una carga por foto no deben alterar otra operación.
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                AssistantErrors.NothingPending);
        }

        if (TryParseIndexedCallback(callback_data, duplicate_add_prefix, out var add_token, out var add_index))
        {
            return await ResolveDuplicateAsync(
                conversation,
                add_token,
                add_index,
                AssistantDuplicateAction.AddToExisting,
                now,
                cancellation_token);
        }

        if (TryParseIndexedCallback(callback_data, duplicate_new_prefix, out var new_token, out var new_index))
        {
            return await ResolveDuplicateAsync(
                conversation,
                new_token,
                new_index,
                AssistantDuplicateAction.CreateNew,
                now,
                cancellation_token);
        }

        if (TryParseIndexedCallback(callback_data, duplicate_skip_prefix, out var skip_token, out var skip_index))
        {
            return await ResolveDuplicateAsync(
                conversation,
                skip_token,
                skip_index,
                AssistantDuplicateAction.Skip,
                now,
                cancellation_token);
        }

        if (TryParseIndexedCallback(callback_data, destination_pick_prefix, out var dst_token, out var dst_index))
        {
            return ChooseIndexedDestination(conversation, dst_token, dst_index, now);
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

        if (TryParseTokenCallback(callback_data, item_destinations_prefix, out var items_token))
        {
            var begin_items = conversation.BeginItemDestinations(items_token, now);
            return begin_items.IsFailure
                ? Result<IReadOnlyList<AssistantReply>>.Failure(begin_items.Error!)
                : await BuildItemDestinationPromptAsync(conversation, begin_items.Value!, null, cancellation_token);
        }

        if (TryParseIndexedCallback(callback_data, item_destination_pick_prefix, out var item_pick_token, out var item_pick_index))
        {
            var current = conversation.Pending;
            if (current is null || item_pick_index < 0 || item_pick_index >= current.DestinationOptions.Count)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);
            }

            return await ChooseItemDestinationAsync(
                conversation,
                item_pick_token,
                current.DestinationOptions[item_pick_index],
                cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, item_destination_existing_prefix, out var existing_token))
        {
            var current = conversation.Pending;
            if (current?.DestinationItemIndex is not { } current_index
                || current.Items[current_index].Duplicate?.Location is not { } existing_place)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);
            }

            return await ChooseItemDestinationAsync(conversation, existing_token, existing_place, cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, item_destination_search_prefix, out var item_search_token))
        {
            return PromptForTypedDestination(conversation, item_search_token, now);
        }

        if (TryParseTokenCallback(callback_data, rename_prefix, out var rename_token))
        {
            return StartRename(conversation, rename_token, now);
        }

        if (TryParseIndexedCallback(callback_data, rename_item_prefix, out var rename_item_token, out var rename_index))
        {
            var begin_result = conversation.BeginRename(rename_item_token, rename_index, now);
            return begin_result.IsFailure
                ? Result<IReadOnlyList<AssistantReply>>.Failure(begin_result.Error!)
                : Result<IReadOnlyList<AssistantReply>>.Success(
                    BuildRenamePrompt(begin_result.Value!, rename_index));
        }

        if (TryParseTokenCallback(callback_data, rename_back_prefix, out var back_token))
        {
            var stop_result = conversation.StopRename(back_token, now);
            return stop_result.IsFailure
                ? Result<IReadOnlyList<AssistantReply>>.Failure(stop_result.Error!)
                : Result<IReadOnlyList<AssistantReply>>.Success(
                    BuildConfirmationPreview(stop_result.Value!));
        }

        if (TryParseTokenCallback(callback_data, confirm_prefix, out var confirm_token))
        {
            var confirm_result = conversation.Confirm(confirm_token, now);
            if (confirm_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantReply>>.Failure(confirm_result.Error!);
            }

            return await ExecuteConfirmedLoadAsync(
                conversation,
                confirm_result.Value!,
                cancellation_token);
        }

        if (TryParseTokenCallback(callback_data, cancel_prefix, out var cancel_token))
        {
            return Cancel(chat_id, cancel_token);
        }

        return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);
    }

    public Result<IReadOnlyList<AssistantReply>> Cancel(long chat_id, string? token = null)
    {
        var conversation = _conversations.GetOrCreate(chat_id);
        var cancel_result = conversation.Cancel(token, _clock.UtcNow);
        if (cancel_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(cancel_result.Error!);
        }

        var message = cancel_result.Value switch
        {
            AssistantCancelOutcome.Cancelled => AssistantText.Cancelled("No se guardó ningún cambio."),
            AssistantCancelOutcome.Expired =>
                $"{AssistantText.Title(AssistantText.icon_info, "La operación ya había vencido")}\nNo se guardó ningún cambio.",
            _ => $"{AssistantText.icon_info} No hay ninguna operación en curso para cancelar."
        };

        return Result<IReadOnlyList<AssistantReply>>.Success([new AssistantReply(message)]);
    }

    private async Task<Result<IReadOnlyList<AssistantDraftItem>>> AttachDuplicatesAsync(
        IReadOnlyList<AssistantDraftItem> drafts,
        CancellationToken cancellation_token)
    {
        var enriched = new List<AssistantDraftItem>(drafts.Count);
        foreach (var draft in drafts)
        {
            var duplicate_result = await FindDuplicateAsync(draft, cancellation_token);
            if (duplicate_result.IsFailure)
            {
                return Result<IReadOnlyList<AssistantDraftItem>>.Failure(duplicate_result.Error!);
            }

            enriched.Add(duplicate_result.Value is null
                ? draft
                : draft with { Duplicate = duplicate_result.Value });
        }

        return Result<IReadOnlyList<AssistantDraftItem>>.Success(enriched);
    }

    private async Task<Result<AssistantDuplicateMatch?>> FindDuplicateAsync(
        AssistantDraftItem draft,
        CancellationToken cancellation_token)
    {
        if (!string.IsNullOrWhiteSpace(draft.Barcode))
        {
            var barcode_search = await _inventory.SearchAsync(
                draft.Barcode,
                cancellation_token);
            if (barcode_search.IsFailure)
            {
                return Result<AssistantDuplicateMatch?>.Failure(barcode_search.Error!);
            }

            var barcode_match = barcode_search.Value!.FirstOrDefault(match =>
                string.Equals(match.Barcode, draft.Barcode, StringComparison.Ordinal));
            if (barcode_match is not null)
            {
                return Result<AssistantDuplicateMatch?>.Success(new AssistantDuplicateMatch(
                    barcode_match.ItemId,
                    barcode_match.Name,
                    barcode_match.CategoryName,
                    barcode_match.LocationPath,
                    barcode_match.TotalQuantity,
                    barcode_match.Unit,
                    "código de barras")
                {
                    Location = ExistingLocation(barcode_match)
                });
            }
        }

        var name_search = await _inventory.SearchAsync(draft.Name, cancellation_token);
        if (name_search.IsFailure)
        {
            return Result<AssistantDuplicateMatch?>.Failure(name_search.Error!);
        }

        var normalized_draft_name = NormalizeComparison(draft.Name);
        var name_match = name_search.Value!.FirstOrDefault(match =>
            string.Equals(
                NormalizeComparison(match.Name),
                normalized_draft_name,
                StringComparison.Ordinal));
        if (name_match is null)
        {
            return Result<AssistantDuplicateMatch?>.Success(null);
        }

        return Result<AssistantDuplicateMatch?>.Success(new AssistantDuplicateMatch(
            name_match.ItemId,
            name_match.Name,
            name_match.CategoryName,
            name_match.LocationPath,
            name_match.TotalQuantity,
            name_match.Unit,
            "nombre exacto")
        {
            Location = ExistingLocation(name_match)
        });
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ResolveDuplicateAsync(
        AssistantConversation conversation,
        string token,
        int item_index,
        AssistantDuplicateAction action,
        DateTimeOffset now,
        CancellationToken cancellation_token)
    {
        var resolve_result = conversation.ResolveDuplicate(token, item_index, action, now);
        if (resolve_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(resolve_result.Error!);
        }

        var updated = resolve_result.Value!;
        if (conversation.State == AssistantConversationState.Idle)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(
                    $"{AssistantText.Title(AssistantText.icon_info, "Omitiste todos los artículos")}\nNo se guardó ningún cambio.")
            ]);
        }

        if (updated.Step == AssistantPendingStep.ResolveDuplicates)
        {
            var next_index = updated.NextDuplicateIndex()!.Value;
            return Result<IReadOnlyList<AssistantReply>>.Success(
                BuildDuplicatePrompt(updated, next_index, include_intro: false));
        }

        return await ContinueToDestinationAsync(
            conversation,
            updated,
            BuildDetectedSummary(updated),
            cancellation_token);
    }

    private Result<IReadOnlyList<AssistantReply>> ChooseIndexedDestination(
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

        if (index < 0 || index >= pending.DestinationOptions.Count)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.InvalidToken);
        }

        var destination = pending.DestinationOptions[index];
        var choose_result = conversation.ChooseDestination(token, destination, now);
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
                AssistantText.Question(pending.DestinationItemIndex is { } item_index
                    ? $"¿Dónde guardo «{pending.Items[item_index].Name}»?"
                    : "¿En qué espacio lo guardo?") + "\n" +
                "Escribí el nombre del espacio (por ejemplo: Heladera, Alacena o Estante 2).\n" +
                AssistantText.Hint("Solo busco espacios que ya existen; no se crea ninguno nuevo."))
            {
                Buttons = [AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token)]
            }
        ]);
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
        var active = pending.ActiveItems;
        lines.Add(AssistantText.Question(active.Count > 1
            ? "¿Dónde guardo todo junto?"
            : "¿En qué espacio lo guardo?"));
        if (active.Count > 1 && active.Any(item => item.IsAddition && item.Duplicate!.Location is not null))
        {
            lines.Add(AssistantText.Hint("Lo que se suma a un artículo que ya tenés queda junto a él."));
        }
        if (options.Count == 0)
        {
            lines.Add("Escribí el nombre del espacio (por ejemplo: Heladera o Alacena).");
            AddItemDestinationsButton(buttons, pending);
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
            AddItemDestinationsButton(buttons, pending);
            buttons.Add(AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token));
        }

        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', lines))
            {
                Buttons = buttons
            }));
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ExecuteConfirmedLoadAsync(
        AssistantConversation conversation,
        AssistantConfirmedLoad confirmed,
        CancellationToken cancellation_token)
    {
        try
        {
            return await ExecuteConfirmedLoadCoreAsync(conversation, confirmed, cancellation_token);
        }
        finally
        {
            // La foto original no se guarda: solo los recortes adjuntos a cada artículo.
            ClearBytes(confirmed.Photo?.JpegBytes);
        }
    }

    /// <summary>
    /// Recorta la foto al recuadro del artículo y la adjunta. Sin recuadro, se
    /// usa la foto entera solo si es el único artículo de la carga. Un error
    /// con la foto no deshace el alta.
    /// </summary>
    private async Task<string?> AttachPhotoAsync(
        Guid item_id,
        AssistantDraftItem item,
        AssistantConfirmedLoad confirmed,
        CancellationToken cancellation_token)
    {
        if (confirmed.Photo is not { } photo || item_id == Guid.Empty)
        {
            return null;
        }

        AssistantPhotoContent? item_photo = null;
        try
        {
            if (item.PhotoBox is { } box)
            {
                var crop_result = _sanitizer.Crop(photo, box);
                if (crop_result.IsFailure)
                {
                    return null;
                }

                item_photo = crop_result.Value!;
            }
            else if (confirmed.Items.Count == 1)
            {
                item_photo = photo;
            }
            else
            {
                return null;
            }

            var attach_result = await _inventory.AttachItemPhotoAsync(
                item_id,
                item_photo,
                cancellation_token);
            if (attach_result.IsFailure)
            {
                return null;
            }

            return ReferenceEquals(item_photo, photo) ? whole_photo_note : cropped_photo_note;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
        finally
        {
            if (item_photo is not null && !ReferenceEquals(item_photo, photo))
            {
                ClearBytes(item_photo.JpegBytes);
            }
        }
    }

    private async Task<Result<IReadOnlyList<AssistantReply>>> ExecuteConfirmedLoadCoreAsync(
        AssistantConversation conversation,
        AssistantConfirmedLoad confirmed,
        CancellationToken cancellation_token)
    {
        var saved = new List<(AssistantDraftItem Item, bool AddedToExisting)>();
        var several_places = confirmed.Items
            .Select(item => (item.Destination ?? confirmed.Destination).SpaceId)
            .Distinct()
            .Count() > 1;
        var failed = new List<(AssistantDraftItem Item, string Reason)>();
        var with_photo = new List<(AssistantDraftItem Item, string Note)>();

        foreach (var item in confirmed.Items)
        {
            var place = item.Destination ?? confirmed.Destination;
            var is_addition = item.Duplicate is not null
                && item.DuplicateAction == AssistantDuplicateAction.AddToExisting;

            Result operation_result;
            if (is_addition)
            {
                operation_result = await _inventory.AddStockAsync(
                    new AssistantStockAddition(
                        item.Duplicate!.ItemId,
                        place.SpaceId,
                        item.Quantity,
                        item.ExpiryDate),
                    cancellation_token);
            }
            else
            {
                var create_result = await _inventory.CreateItemAsync(
                    new AssistantNewItem(
                        item.Name,
                        item.CategoryId,
                        string.Empty,
                        item.Unit,
                        0m,
                        place.SpaceId,
                        item.Quantity,
                        item.ExpiryDate,
                        item.Brand,
                        item.Barcode,
                        item.Attributes),
                    cancellation_token);
                operation_result = create_result.IsSuccess
                    ? Result.Success()
                    : Result.Failure(create_result.Error!);
                var photo_note = create_result.IsSuccess
                    ? await AttachPhotoAsync(
                        create_result.Value,
                        item,
                        confirmed,
                        cancellation_token)
                    : null;
                if (photo_note is not null)
                {
                    with_photo.Add((item, photo_note));
                }
            }

            if (operation_result.IsSuccess)
            {
                saved.Add((item, is_addition));
            }
            else
            {
                failed.Add((item, operation_result.Error?.Message ?? "No se pudo guardar el artículo."));
            }
        }

        if (failed.Count == 0)
        {
            var success_lines = new List<string>
            {
                AssistantText.Done($"Guardé {AssistantText.Count(saved.Count, "artículo", "artículos")}"),
                several_places
                    ? $"{AssistantText.icon_location} Cada uno en su lugar"
                    : $"{AssistantText.icon_location} En {AssistantText.BoldPath(confirmed.Destination.Path)}",
                string.Empty
            };
            AddSavedLines(success_lines, saved, with_photo, several_places ? confirmed.Destination : null);

            return Result<IReadOnlyList<AssistantReply>>.Success(
                AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', success_lines))));
        }

        var retry_items = failed.Select(entry => entry.Item).ToArray();
        var retry_result = conversation.BeginRetryLoad(
            retry_items,
            confirmed.Destination,
            _clock.UtcNow);

        var report_lines = new List<string>();
        if (saved.Count > 0)
        {
            report_lines.Add(AssistantText.Done($"Guardé {AssistantText.Count(saved.Count, "artículo", "artículos")}"));
            report_lines.Add(several_places
                ? $"{AssistantText.icon_location} Cada uno en su lugar"
                : $"{AssistantText.icon_location} En {AssistantText.BoldPath(confirmed.Destination.Path)}");
            AddSavedLines(report_lines, saved, with_photo, several_places ? confirmed.Destination : null);
            report_lines.Add(string.Empty);
        }

        report_lines.Add(AssistantText.Title(
            AssistantText.icon_warning,
            $"No pude guardar {AssistantText.Count(failed.Count, "artículo", "artículos")}"));
        foreach (var (item, reason) in failed)
        {
            report_lines.Add($"• {AssistantText.Bold(item.Name)}: {AssistantText.Escape(reason)}");
        }

        report_lines.Add(string.Empty);
        report_lines.Add(AssistantText.Question("¿Lo intento de nuevo?"));

        var buttons = retry_result.IsSuccess
            ? new[]
            {
                AssistantText.Action(AssistantText.retry_label, confirm_prefix + retry_result.Value!.Token),
                AssistantText.Action(AssistantText.cancel_label, cancel_prefix + retry_result.Value.Token)
            }
            : Array.Empty<AssistantButton>();

        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', report_lines))
            {
                Buttons = buttons
            }));
    }

    private static IReadOnlyList<AssistantReply> BuildDuplicatePrompt(
        AssistantPendingOperation pending,
        int item_index,
        bool include_intro)
    {
        var item = pending.Items[item_index];
        var duplicate = item.Duplicate!;
        var lines = new List<string>();
        if (include_intro)
        {
            lines.Add(pending.IsWrittenList
                ? AssistantText.Title(
                    AssistantText.icon_item,
                    $"Anoté {AssistantText.Count(pending.Items.Count, "artículo", "artículos")}")
                : AssistantText.Title(
                    AssistantText.icon_photo,
                    $"Detecté {AssistantText.Count(pending.Items.Count, "artículo", "artículos")} en la foto"));
            lines.Add(string.Empty);
        }

        var estimated_note = item.IsEstimated ? $" {AssistantText.Italic("(estimado)")}" : string.Empty;
        lines.Add(AssistantText.Title(AssistantText.icon_duplicate, "Ya tenés algo parecido"));
        lines.Add(AssistantText.Hint($"Coincide por {duplicate.MatchedBy}."));
        lines.Add(string.Empty);
        lines.Add(
            (pending.IsWrittenList
                ? $"{AssistantText.icon_new} Lo que anotaste: {AssistantText.Bold(item.Name)} — "
                : $"{AssistantText.icon_photo} En la foto: {AssistantText.Bold(item.Name)} — ") +
            $"{AssistantText.Escape(FormatQuantity(item.Quantity, item.Unit))}{estimated_note}");
        lines.Add(
            $"{AssistantText.icon_item} En el inventario: {AssistantText.Bold(duplicate.Name)} — " +
            $"{AssistantText.Escape(FormatQuantity(duplicate.TotalQuantity, duplicate.Unit))}");
        lines.Add($"    {AssistantText.icon_location} {AssistantText.Path(duplicate.LocationPath)}");
        lines.Add(string.Empty);
        lines.Add(AssistantText.Question("¿Qué hago con este artículo?"));

        var buttons = new List<AssistantButton>
        {
            AssistantText.Action(AssistantText.add_to_existing_label, $"{duplicate_add_prefix}{pending.Token}:{item_index}"),
            AssistantText.Action(AssistantText.create_new_label, $"{duplicate_new_prefix}{pending.Token}:{item_index}"),
            AssistantText.Option(AssistantText.skip_item_label, $"{duplicate_skip_prefix}{pending.Token}:{item_index}"),
            AssistantText.Option(AssistantText.cancel_label, cancel_prefix + pending.Token)
        };

        return AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', lines))
        {
            Buttons = buttons
        });
    }

    /// <summary>
    /// Con un solo artículo para crear pide el nombre directamente; con varios,
    /// muestra un botón por artículo para elegir cuál renombrar.
    /// </summary>
    private static Result<IReadOnlyList<AssistantReply>> StartRename(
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

        var renamable = RenamableIndexes(pending);
        if (renamable.Count == 1)
        {
            var begin_result = conversation.BeginRename(token, renamable[0], now);
            return begin_result.IsFailure
                ? Result<IReadOnlyList<AssistantReply>>.Failure(begin_result.Error!)
                : Result<IReadOnlyList<AssistantReply>>.Success(
                    BuildRenamePrompt(begin_result.Value!, renamable[0]));
        }

        if (renamable.Count == 0)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(AssistantErrors.NothingPending);
        }

        var buttons = renamable
            .Select(index => AssistantText.Option(
                $"{AssistantText.icon_rename} {Shorten(pending.Items[index].Name, 40)}",
                $"{rename_item_prefix}{pending.Token}:{index}"))
            .Append(AssistantText.Action(AssistantText.back_label, rename_back_prefix + pending.Token))
            .ToArray();
        return Result<IReadOnlyList<AssistantReply>>.Success([
            new AssistantReply(
                AssistantText.Question("¿A qué artículo le cambio el nombre?"))
            {
                Buttons = buttons
            }
        ]);
    }

    private static IReadOnlyList<AssistantReply> BuildRenamePrompt(
        AssistantPendingOperation pending,
        int item_index) =>
    [
        new AssistantReply(
            AssistantText.Title(AssistantText.icon_rename, "Cambiar nombre") + "\n" +
            $"Ahora se llama {AssistantText.Bold(pending.Items[item_index].Name)}.\n" +
            AssistantText.Question("¿Cómo querés que se llame?") + "\n" +
            AssistantText.Hint("Escribí el nombre nuevo en un mensaje."))
        {
            Buttons = [AssistantText.Action(AssistantText.back_label, rename_back_prefix + pending.Token)]
        }
    ];

    private static IReadOnlyList<int> RenamableIndexes(AssistantPendingOperation pending) =>
        Enumerable.Range(0, pending.Items.Count)
            .Where(index => AssistantConversation.IsRenamable(pending.Items[index]))
            .ToArray();

    private Result<IReadOnlyList<AssistantReply>> ApplyRename(
        AssistantConversation conversation,
        AssistantPendingOperation pending,
        string text)
    {
        var old_name = pending.Items[pending.RenamingIndex!.Value].Name;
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
        var new_name = updated.Items[pending.RenamingIndex.Value].Name;
        var replies = new List<AssistantReply>
        {
            new(AssistantText.Done($"Cambié «{old_name}» por «{new_name}»"))
        };
        replies.AddRange(BuildConfirmationPreview(updated));
        return Result<IReadOnlyList<AssistantReply>>.Success(replies);
    }

    private static IReadOnlyList<AssistantReply> BuildAmbiguousDestinationsReply(
        AssistantPendingOperation pending,
        string query,
        string pick_prefix)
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
                $"{pick_prefix}{pending.Token}:{index}"));
        }

        buttons.Add(AssistantText.Action(
            AssistantText.search_destination_label,
            (pick_prefix == item_destination_pick_prefix ? item_destination_search_prefix : destination_other_prefix) + pending.Token));
        buttons.Add(AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token));

        return AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', lines))
        {
            Buttons = buttons
        });
    }

    private static IReadOnlyList<AssistantReply> BuildConfirmationPreview(
        AssistantPendingOperation pending)
    {
        var active_items = pending.Items
            .Where(item => item.DuplicateAction != AssistantDuplicateAction.Skip)
            .ToArray();
        var several_places = active_items
            .Select(item => (item.Destination ?? pending.Destination!).SpaceId)
            .Distinct()
            .Count() > 1;
        var single_place = active_items.FirstOrDefault()?.Destination ?? pending.Destination!;
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_item, "Revisá antes de guardar"),
            several_places
                ? $"{AssistantText.icon_location} Cada uno en su lugar"
                : $"{AssistantText.icon_location} Destino: {AssistantText.BoldPath(single_place.Path)}",
            string.Empty
        };

        for (var index = 0; index < active_items.Length; index++)
        {
            var item = active_items[index];
            var action_label = item.Duplicate is not null
                && item.DuplicateAction == AssistantDuplicateAction.AddToExisting
                ? $"{AssistantText.icon_add} se suma al existente"
                : $"{AssistantText.icon_new} nuevo";
            var estimated_note = item.IsEstimated ? " · cantidad estimada" : string.Empty;
            lines.Add(
                $"{index + 1}. {AssistantText.Bold(item.Name)} — " +
                AssistantText.Escape(FormatQuantity(item.Quantity, item.Unit)));
            lines.Add($"    {action_label}{AssistantText.Escape(estimated_note)}");
            if (several_places)
            {
                lines.Add($"    {AssistantText.icon_location} {AssistantText.Path((item.Destination ?? pending.Destination!).Path)}");
            }

            lines.Add($"    {AssistantText.icon_category} {AssistantText.Escape(item.CategoryName)}");

            if (!string.IsNullOrWhiteSpace(item.Brand))
            {
                lines.Add($"    {AssistantText.icon_brand} {AssistantText.Escape(item.Brand)}");
            }

            if (item.ExpiryDate is { } expiry)
            {
                lines.Add($"    {AssistantText.icon_expiry} Vence {AssistantText.Date(expiry)}");
            }

            if (!string.IsNullOrWhiteSpace(item.Barcode))
            {
                lines.Add($"    {AssistantText.icon_barcode} {AssistantText.Escape(item.Barcode)}");
            }

            if (item.Attributes is { Count: > 0 })
            {
                var details = string.Join(
                    ", ",
                    item.Attributes.Select(pair => $"{pair.Key}: {pair.Value}"));
                lines.Add($"    {AssistantText.icon_details} {AssistantText.Escape(details)}");
            }
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Question(active_items.Length == 1
            ? "¿Guardo este artículo?"
            : $"¿Guardo estos {active_items.Length} artículos?"));

        var buttons = new List<AssistantButton>
        {
            AssistantText.Action(AssistantText.save_label, confirm_prefix + pending.Token),
            AssistantText.Action(AssistantText.cancel_label, cancel_prefix + pending.Token)
        };
        if (RenamableIndexes(pending).Count > 0)
        {
            buttons.Add(AssistantText.Option(AssistantText.rename_label, rename_prefix + pending.Token));
        }

        buttons.Add(AssistantText.Option(AssistantText.change_destination_label, destination_change_prefix + pending.Token));
        AddItemDestinationsButton(buttons, pending);

        return AssistantMessageChunker.Split(new AssistantReply(string.Join('\n', lines))
        {
            Buttons = buttons
        });
    }

    /// <summary>
    /// Con dos o más artículos se ofrece elegir el lugar de cada uno en lugar
    /// de guardar todo junto.
    /// </summary>
    private static void AddItemDestinationsButton(List<AssistantButton> buttons, AssistantPendingOperation pending)
    {
        if (pending.ActiveItems.Count > 1)
        {
            buttons.Add(AssistantText.Option(AssistantText.each_place_label, item_destinations_prefix + pending.Token));
        }
    }

    /// <summary>Ubicación del lote con más cantidad del artículo existente.</summary>
    private static AssistantDestination? ExistingLocation(AssistantItemMatch match)
    {
        var lot = match.Lots
            .Where(entry => entry.SpaceId != Guid.Empty)
            .OrderByDescending(entry => entry.Quantity)
            .FirstOrDefault();
        if (lot is null)
        {
            return null;
        }

        var name = lot.SpacePath.Split('›').Last().Trim();
        return new AssistantDestination(lot.SpaceId, name.Length == 0 ? lot.SpacePath : name, lot.SpacePath);
    }

    private static string BuildDetectedSummary(AssistantPendingOperation pending)
    {
        var active = pending.ActiveItems;
        var lines = new List<string>
        {
            pending.IsWrittenList
                ? AssistantText.Title(AssistantText.icon_item, $"Anoté {AssistantText.Count(active.Count, "artículo", "artículos")}")
                : AssistantText.Title(
                    AssistantText.icon_photo,
                    $"Detecté {AssistantText.Count(active.Count, "artículo", "artículos")}")
        };
        foreach (var item in active)
        {
            var estimated_note = item.IsEstimated ? " (estimado)" : string.Empty;
            var expiry_note = item.ExpiryDate is { } expiry
                ? $" · {AssistantText.icon_expiry} {AssistantText.Date(expiry)}"
                : string.Empty;
            lines.Add(
                $"• {AssistantText.Bold(item.Name)} — " +
                AssistantText.Escape($"{FormatQuantity(item.Quantity, item.Unit)}{estimated_note}") +
                $" · {AssistantText.Escape(item.CategoryName)}{expiry_note}");
        }

        return string.Join('\n', lines);
    }

    private static void AddSavedLines(
        List<string> lines,
        IEnumerable<(AssistantDraftItem Item, bool AddedToExisting)> saved,
        IReadOnlyList<(AssistantDraftItem Item, string Note)> with_photo,
        AssistantDestination? shared_destination)
    {
        foreach (var (item, added) in saved)
        {
            var mode = added
                ? $"{AssistantText.icon_add} sumado al existente"
                : $"{AssistantText.icon_new} nuevo";
            var photo = with_photo.FirstOrDefault(entry => ReferenceEquals(entry.Item, item));
            var photo_note = photo.Note is null
                ? string.Empty
                : $" · {AssistantText.icon_photo} {photo.Note}";
            var place_note = shared_destination is null
                ? string.Empty
                : $"\n    {AssistantText.icon_location} {AssistantText.Path((item.Destination ?? shared_destination).Path)}";
            lines.Add(
                $"• {AssistantText.Bold(item.Name)} — " +
                $"{AssistantText.Escape(FormatQuantity(item.Quantity, item.Unit))} · {mode}{photo_note}{place_note}");
        }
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
        if (preferred is null)
        {
            return destinations;
        }

        return [preferred, .. destinations.Where(destination => destination.SpaceId != preferred_id)];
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

    private static void ClearBytes(byte[]? bytes)
    {
        if (bytes is not null)
        {
            Array.Clear(bytes);
        }
    }

    private static string Shorten(string value, int maximum_length)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= maximum_length
            ? trimmed
            : trimmed[..(maximum_length - 1)].TrimEnd() + "…";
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
