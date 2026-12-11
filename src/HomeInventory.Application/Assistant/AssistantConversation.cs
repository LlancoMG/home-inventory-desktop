using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

public enum AssistantConversationState
{
    Idle,
    AwaitingDuplicateResolution,
    AwaitingDestination,
    AwaitingConfirmation,
    AwaitingDetails
}

public enum AssistantPendingKind
{
    PhotoLoad,
    TextLoad,
    OptionalDetails
}

public enum AssistantPendingStep
{
    ResolveDuplicates,
    ChooseDestination,
    ConfirmLoad,
    ConfirmTextLoad,
    AskOptionalField,
    ChooseItemDestination
}

/// <summary>
/// Datos opcionales que se piden después de guardar un artículo escrito en el
/// chat. El orden es fijo y cada uno se puede omitir.
/// </summary>
public enum AssistantOptionalField
{
    ExpiryDate,
    Quantity,
    Description,
    Brand,
    Category,
    MinimumStock
}

public enum AssistantCancelOutcome
{
    Cancelled,
    NothingToCancel,
    Expired
}

public enum AssistantDuplicateAction
{
    CreateNew,
    AddToExisting,
    Skip
}

public sealed record AssistantDuplicateMatch(
    Guid ItemId,
    string Name,
    string CategoryName,
    string LocationPath,
    decimal TotalQuantity,
    UnitOfMeasure Unit,
    string MatchedBy)
{
    /// <summary>Espacio donde ya está guardado el artículo existente, si tiene stock.</summary>
    public AssistantDestination? Location { get; init; }
}

public sealed record AssistantDraftItem(
    string Name,
    string CategoryName,
    decimal Quantity,
    UnitOfMeasure Unit,
    DateOnly? ExpiryDate = null,
    string? Brand = null,
    string? Barcode = null,
    bool IsEstimated = false,
    IReadOnlyDictionary<string, string>? Attributes = null)
{
    public Guid CategoryId { get; init; }

    public AssistantDuplicateMatch? Duplicate { get; init; }

    public AssistantDuplicateAction? DuplicateAction { get; init; }

    /// <summary>
    /// La cantidad vino en el pedido («agregá 2 leches»); el alta por texto no
    /// vuelve a preguntarla entre los datos opcionales.
    /// </summary>
    public bool QuantityProvided { get; init; }

    /// <summary>Recuadro del artículo en la foto de la carga, si el modelo lo indicó.</summary>
    public AssistantBoundingBox? PhotoBox { get; init; }

    /// <summary>
    /// Lugar propio del artículo. Si es nulo se guarda en el destino común de
    /// la carga.
    /// </summary>
    public AssistantDestination? Destination { get; init; }

    public bool IsAddition => Duplicate is not null && DuplicateAction == AssistantDuplicateAction.AddToExisting;

    public bool NeedsDuplicateResolution => Duplicate is not null && DuplicateAction is null;
}

public sealed record AssistantPendingOperation(
    string Token,
    AssistantPendingStep Step,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<AssistantDraftItem> Items,
    AssistantDestination? Destination = null)
{
    public AssistantPendingKind Kind { get; init; } = AssistantPendingKind.PhotoLoad;

    public string? DestinationQuery { get; init; }

    public IReadOnlyList<AssistantDestination> DestinationOptions { get; init; } = [];

    public IReadOnlyList<AssistantCategoryOption> CategoryOptions { get; init; } = [];

    public UnitOfMeasure? PendingUnit { get; init; }

    public IReadOnlyList<AssistantCategoryField> PendingChoiceFields { get; init; } = [];

    public AssistantCategoryField? PendingChoiceField { get; init; }

    public Guid? SavedItemId { get; init; }

    public string? SavedItemName { get; init; }

    public AssistantOptionalField? OptionalField { get; init; }

    public IReadOnlyList<AssistantOptionalField> RemainingFields { get; init; } = [];

    /// <summary>
    /// Foto saneada de una carga por foto. Se conserva en memoria hasta
    /// confirmar para recortar cada artículo; se borra al cancelar o vencer.
    /// </summary>
    public AssistantPhotoContent? Photo { get; init; }

    /// <summary>Índice del artículo que espera un nombre nuevo escrito en el chat.</summary>
    public int? RenamingIndex { get; init; }

    /// <summary>Artículo que espera su lugar cuando se elige el lugar de cada uno.</summary>
    public int? DestinationItemIndex { get; init; }

    /// <summary>La carga vino de una lista escrita o dictada, no de una foto.</summary>
    public bool IsWrittenList { get; init; }

    public IReadOnlyList<AssistantDraftItem> ActiveItems =>
        [.. Items.Where(item => item.DuplicateAction != AssistantDuplicateAction.Skip)];

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public int? NextDuplicateIndex()
    {
        for (var index = 0; index < Items.Count; index++)
        {
            if (Items[index].NeedsDuplicateResolution)
            {
                return index;
            }
        }

        return null;
    }
}

public sealed record AssistantConfirmedLoad(
    string Token,
    IReadOnlyList<AssistantDraftItem> Items,
    AssistantDestination Destination,
    DateTimeOffset ConfirmedAt)
{
    /// <summary>Foto saneada de la carga; quien la usa debe borrarla al terminar.</summary>
    public AssistantPhotoContent? Photo { get; init; }
}

/// <summary>
/// Estado de una conversación por chat. Mantiene una sola operación pendiente,
/// con token opaco, vencimiento y consumo único: un botón repetido o viejo no
/// puede duplicar un alta.
/// </summary>
public sealed class AssistantConversation
{
    public const int maximum_items = 10;
    public static readonly TimeSpan default_pending_lifetime = TimeSpan.FromMinutes(10);

    private readonly object _sync = new();
    private AssistantPendingOperation? _pending;
    private Guid? _last_destination_id;

    public AssistantConversation(long chat_id)
    {
        ChatId = chat_id;
    }

    public long ChatId { get; }

    public AssistantConversationState State
    {
        get
        {
            lock (_sync)
            {
                return PendingState(_pending);
            }
        }
    }

    public AssistantPendingOperation? Pending
    {
        get
        {
            lock (_sync)
            {
                return _pending;
            }
        }
    }

    public Guid? LastDestinationId
    {
        get
        {
            lock (_sync)
            {
                return _last_destination_id;
            }
        }
    }

    /// <summary>
    /// Inicia una carga pendiente. El destino todavía no se conoce: la
    /// conversación queda esperando que el usuario lo elija.
    /// </summary>
    public Result<AssistantPendingOperation> BeginLoad(
        IReadOnlyList<AssistantDraftItem> items,
        DateTimeOffset now,
        TimeSpan? lifetime = null,
        AssistantPhotoContent? photo = null,
        string? destination_query = null,
        bool is_written_list = false)
    {
        lock (_sync)
        {
            ExpireIfNeeded(now);

            if (items is null || items.Count == 0)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NoItems);
            }

            if (items.Count > maximum_items)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.TooManyItems);
            }

            if (_pending is not null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.OperationInProgress);
            }

            var effective_lifetime = lifetime ?? default_pending_lifetime;
            if (effective_lifetime <= TimeSpan.Zero)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidLifetime);
            }

            var copied_items = items.ToArray();
            var initial_step = copied_items.Any(item => item.NeedsDuplicateResolution)
                ? AssistantPendingStep.ResolveDuplicates
                : AssistantPendingStep.ChooseDestination;

            _pending = new AssistantPendingOperation(
                Guid.CreateVersion7().ToString("N"),
                initial_step,
                now,
                now.Add(effective_lifetime),
                copied_items)
            {
                Photo = photo,
                DestinationQuery = string.IsNullOrWhiteSpace(destination_query) ? null : destination_query.Trim(),
                IsWrittenList = is_written_list
            };

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>
    /// Marca qué artículo de la vista previa se va a renombrar; el próximo
    /// texto del chat se toma como su nombre nuevo.
    /// </summary>
    public Result<AssistantPendingOperation> BeginRename(
        string token,
        int item_index,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            var check = CheckRenamable(token, now);
            if (check.IsFailure)
            {
                return check;
            }

            if (item_index < 0
                || item_index >= _pending!.Items.Count
                || !IsRenamable(_pending.Items[item_index]))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            _pending = _pending with { RenamingIndex = item_index };
            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>Aplica el nombre nuevo al artículo marcado con <see cref="BeginRename"/>.</summary>
    public Result<AssistantPendingOperation> RenameItem(
        string token,
        string new_name,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            var check = CheckRenamable(token, now);
            if (check.IsFailure)
            {
                return check;
            }

            if (_pending!.RenamingIndex is not { } index)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            var name = NormalizeName(new_name);
            if (name is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidItemName);
            }

            var items = _pending.Items.ToArray();
            items[index] = items[index] with { Name = name };
            _pending = _pending with
            {
                Items = items,
                RenamingIndex = null
            };
            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>Sale del cambio de nombre sin modificar nada.</summary>
    public Result<AssistantPendingOperation> StopRename(string token, DateTimeOffset now)
    {
        lock (_sync)
        {
            var check = CheckRenamable(token, now);
            if (check.IsFailure)
            {
                return check;
            }

            _pending = _pending! with { RenamingIndex = null };
            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>
    /// Solo se renombran los artículos que se van a crear: los que se suman a
    /// uno existente conservan el nombre del inventario.
    /// </summary>
    public static bool IsRenamable(AssistantDraftItem item) =>
        item.DuplicateAction is null or AssistantDuplicateAction.CreateNew;

    public Result<AssistantPendingOperation> BeginTextLoad(
        AssistantDraftItem item,
        string? destination_query,
        DateTimeOffset now,
        TimeSpan? lifetime = null)
    {
        lock (_sync)
        {
            ExpireIfNeeded(now);

            if (item is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NoItems);
            }

            if (_pending is not null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.OperationInProgress);
            }

            var effective_lifetime = lifetime ?? default_pending_lifetime;
            if (effective_lifetime <= TimeSpan.Zero)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidLifetime);
            }

            var initial_step = item.NeedsDuplicateResolution
                ? AssistantPendingStep.ResolveDuplicates
                : AssistantPendingStep.ChooseDestination;

            var query = string.IsNullOrWhiteSpace(destination_query)
                ? null
                : destination_query.Trim();

            _pending = new AssistantPendingOperation(
                Guid.CreateVersion7().ToString("N"),
                initial_step,
                now,
                now.Add(effective_lifetime),
                [item])
            {
                Kind = AssistantPendingKind.TextLoad,
                DestinationQuery = query
            };

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    public Result<AssistantPendingOperation> BeginRetryLoad(
        IReadOnlyList<AssistantDraftItem> failed_items,
        AssistantDestination destination,
        DateTimeOffset now,
        TimeSpan? lifetime = null)
    {
        lock (_sync)
        {
            ExpireIfNeeded(now);

            if (failed_items is null || failed_items.Count == 0)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NoItems);
            }

            if (failed_items.Count > maximum_items)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.TooManyItems);
            }

            if (_pending is not null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.OperationInProgress);
            }

            if (destination is null || destination.SpaceId == Guid.Empty)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.DestinationRequired);
            }

            var effective_lifetime = lifetime ?? default_pending_lifetime;
            if (effective_lifetime <= TimeSpan.Zero)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidLifetime);
            }

            _pending = new AssistantPendingOperation(
                Guid.CreateVersion7().ToString("N"),
                AssistantPendingStep.ConfirmLoad,
                now,
                now.Add(effective_lifetime),
                [.. failed_items],
                destination);

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>
    /// Pasa a la fase de datos opcionales después de guardar el artículo. La
    /// operación pendiente deja de bloquear una carga nueva cuando se complete o
    /// se cancele.
    /// </summary>
    public Result<AssistantPendingOperation> BeginOptionalDetails(
        Guid item_id,
        string item_name,
        DateTimeOffset now,
        TimeSpan? lifetime = null,
        IReadOnlyCollection<AssistantOptionalField>? skipped_fields = null)
    {
        lock (_sync)
        {
            ExpireIfNeeded(now);

            if (item_id == Guid.Empty || string.IsNullOrWhiteSpace(item_name))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NoItems);
            }

            if (_pending is not null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.OperationInProgress);
            }

            var effective_lifetime = lifetime ?? default_pending_lifetime;
            if (effective_lifetime <= TimeSpan.Zero)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidLifetime);
            }

            var fields = new[]
            {
                AssistantOptionalField.ExpiryDate,
                AssistantOptionalField.Quantity,
                AssistantOptionalField.Description,
                AssistantOptionalField.Brand,
                AssistantOptionalField.Category,
                AssistantOptionalField.MinimumStock
            };
            if (skipped_fields is { Count: > 0 })
            {
                fields = fields.Where(field => !skipped_fields.Contains(field)).ToArray();
            }

            _pending = new AssistantPendingOperation(
                Guid.CreateVersion7().ToString("N"),
                AssistantPendingStep.AskOptionalField,
                now,
                now.Add(effective_lifetime),
                [])
            {
                Kind = AssistantPendingKind.OptionalDetails,
                SavedItemId = item_id,
                SavedItemName = item_name.Trim(),
                OptionalField = fields[0],
                RemainingFields = fields[1..]
            };

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>
    /// Avanza al siguiente dato opcional. Cuando ya no quedan campos, devuelve la
    /// operación con <see cref="AssistantPendingOperation.OptionalField"/> nulo y
    /// libera la conversación.
    /// </summary>
    public Result<AssistantPendingOperation> CompleteOptionalField(
        string token,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            if (_pending.Kind != AssistantPendingKind.OptionalDetails)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (_pending.RemainingFields.Count == 0)
            {
                var completed = _pending with
                {
                    OptionalField = null,
                    RemainingFields = []
                };
                _pending = null;
                return Result<AssistantPendingOperation>.Success(completed);
            }

            var remaining = _pending.RemainingFields.ToArray();
            _pending = _pending with
            {
                OptionalField = remaining[0],
                RemainingFields = remaining[1..],
                PendingUnit = null,
                PendingChoiceField = null,
                PendingChoiceFields = []
            };

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    public Result<AssistantPendingOperation> ResolveDuplicate(
        string token,
        int item_index,
        AssistantDuplicateAction action,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            if (item_index < 0 || item_index >= _pending.Items.Count)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidDuplicateIndex);
            }

            var items = _pending.Items.ToArray();
            if (items[item_index].Duplicate is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidDuplicateIndex);
            }

            items[item_index] = items[item_index] with { DuplicateAction = action };
            var has_unresolved = items.Any(item => item.NeedsDuplicateResolution);
            var has_active = items.Any(item => item.DuplicateAction != AssistantDuplicateAction.Skip);

            var next_step = has_unresolved
                ? AssistantPendingStep.ResolveDuplicates
                : AssistantPendingStep.ChooseDestination;

            var updated = _pending with
            {
                Step = next_step,
                Items = items
            };

            if (!has_unresolved && !has_active)
            {
                ClearPhoto(_pending);
                _pending = null;
            }
            else
            {
                _pending = updated;
            }

            return Result<AssistantPendingOperation>.Success(updated);
        }
    }

    public Result<AssistantPendingOperation> SetDestinationOptions(
        string token,
        IReadOnlyList<AssistantDestination> options,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            _pending = _pending with
            {
                DestinationOptions = [.. options]
            };

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    public Result<AssistantPendingOperation> SetCategoryOptions(
        string token,
        IReadOnlyList<AssistantCategoryOption> options,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            _pending = _pending with
            {
                CategoryOptions = [.. options]
            };

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    public Result<AssistantPendingOperation> SetPendingUnit(
        string token,
        UnitOfMeasure? unit,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            _pending = _pending with { PendingUnit = unit };
            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    public Result<AssistantPendingOperation> BeginChoiceFields(
        string token,
        IReadOnlyList<AssistantCategoryField> fields,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null || _pending.Kind != AssistantPendingKind.OptionalDetails)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            var remaining = fields?.Where(field => field.Options.Count > 0).ToArray() ?? [];
            _pending = _pending with
            {
                PendingChoiceField = remaining.Length == 0 ? null : remaining[0],
                PendingChoiceFields = remaining.Length <= 1 ? [] : remaining[1..]
            };

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    public Result<AssistantPendingOperation> CompleteChoiceField(
        string token,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null || _pending.Kind != AssistantPendingKind.OptionalDetails)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            if (_pending.PendingChoiceFields.Count == 0)
            {
                _pending = _pending with { PendingChoiceField = null };
                return Result<AssistantPendingOperation>.Success(_pending);
            }

            var remaining = _pending.PendingChoiceFields.ToArray();
            _pending = _pending with
            {
                PendingChoiceField = remaining[0],
                PendingChoiceFields = remaining[1..]
            };
            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    public Result<AssistantPendingOperation> ReopenDestinationSelection(
        string token,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            if (_pending.Items.Any(item => item.NeedsDuplicateResolution))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.DuplicateResolutionRequired);
            }

            _pending = _pending with
            {
                Step = AssistantPendingStep.ChooseDestination,
                Destination = null,
                Items = [.. _pending.Items.Select(item => item with { Destination = null })],
                DestinationItemIndex = null,
                RenamingIndex = null
            };

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    public Result<AssistantPendingOperation> ChooseDestination(
        string token,
        AssistantDestination destination,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
            }

            if (_pending.Items.Any(item => item.NeedsDuplicateResolution))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.DuplicateResolutionRequired);
            }

            if (destination is null || destination.SpaceId == Guid.Empty)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.DestinationRequired);
            }

            _pending = _pending with
            {
                Step = _pending.Kind == AssistantPendingKind.TextLoad
                    ? AssistantPendingStep.ConfirmTextLoad
                    : AssistantPendingStep.ConfirmLoad,
                Destination = destination,
                Items = ApplySharedDestination(_pending.Items),
                DestinationItemIndex = null,
                DestinationOptions = [],
                RenamingIndex = null
            };

            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>
    /// Si todo lo que queda se suma a artículos que ya tienen lugar, cada uno
    /// va junto a su existente y no hace falta preguntar el destino.
    /// </summary>
    public static bool CanUseExistingLocations(AssistantPendingOperation pending)
    {
        var active = pending.ActiveItems;
        return active.Count > 0
            && active.All(item => item.IsAddition && item.Duplicate!.Location is not null);
    }

    public Result<AssistantPendingOperation> UseExistingLocations(string token, DateTimeOffset now)
    {
        lock (_sync)
        {
            var check = CheckDestinationStep(token, now);
            if (check.IsFailure)
            {
                return check;
            }

            if (!CanUseExistingLocations(_pending!))
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.DestinationRequired);
            }

            var items = _pending!.Items
                .Select(item => item.IsAddition ? item with { Destination = item.Duplicate!.Location } : item)
                .ToArray();
            _pending = ToConfirmation(_pending with { Items = items });
            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>
    /// Empieza a elegir el lugar de cada artículo, uno por uno, en lugar de
    /// guardar todo junto.
    /// </summary>
    public Result<AssistantPendingOperation> BeginItemDestinations(string token, DateTimeOffset now)
    {
        lock (_sync)
        {
            var check = CheckDestinationStep(token, now);
            if (check.IsFailure)
            {
                return check;
            }

            var first = NextActiveIndex(_pending!.Items, -1);
            if (first is null)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NoItems);
            }

            _pending = _pending with
            {
                Step = AssistantPendingStep.ChooseItemDestination,
                Destination = null,
                Items = [.. _pending.Items.Select(item => item with { Destination = null })],
                DestinationItemIndex = first,
                DestinationOptions = [],
                RenamingIndex = null
            };
            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>
    /// Asigna el lugar del artículo actual y pasa al siguiente. Con el último
    /// queda lista la confirmación.
    /// </summary>
    public Result<AssistantPendingOperation> ChooseItemDestination(
        string token,
        AssistantDestination destination,
        DateTimeOffset now)
    {
        lock (_sync)
        {
            var check = CheckDestinationStep(token, now);
            if (check.IsFailure)
            {
                return check;
            }

            if (_pending!.Step != AssistantPendingStep.ChooseItemDestination
                || _pending.DestinationItemIndex is not { } index)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
            }

            if (destination is null || destination.SpaceId == Guid.Empty)
            {
                return Result<AssistantPendingOperation>.Failure(AssistantErrors.DestinationRequired);
            }

            var items = _pending.Items.ToArray();
            items[index] = items[index] with { Destination = destination };
            var next = NextActiveIndex(items, index);
            _pending = next is null
                ? ToConfirmation(_pending with { Items = items })
                : _pending with
                {
                    Items = items,
                    DestinationItemIndex = next,
                    DestinationOptions = []
                };
            return Result<AssistantPendingOperation>.Success(_pending);
        }
    }

    /// <summary>
    /// Con un destino común, lo que se suma a un artículo existente queda junto
    /// a él; si todo son sumas, el destino elegido vale para todos.
    /// </summary>
    private static AssistantDraftItem[] ApplySharedDestination(IReadOnlyList<AssistantDraftItem> items)
    {
        var active = items.Where(item => item.DuplicateAction != AssistantDuplicateAction.Skip).ToArray();
        var all_additions = active.Length > 0 && active.All(item => item.IsAddition);
        return items
            .Select(item => item with
            {
                Destination = !all_additions && item.IsAddition ? item.Duplicate!.Location : null
            })
            .ToArray();
    }

    private static int? NextActiveIndex(IReadOnlyList<AssistantDraftItem> items, int after)
    {
        for (var index = after + 1; index < items.Count; index++)
        {
            if (items[index].DuplicateAction != AssistantDuplicateAction.Skip)
            {
                return index;
            }
        }

        return null;
    }

    private static AssistantPendingOperation ToConfirmation(AssistantPendingOperation pending)
    {
        var first_place = pending.ActiveItems.Select(item => item.Destination).FirstOrDefault(place => place is not null);
        return pending with
        {
            Step = pending.Kind == AssistantPendingKind.TextLoad
                ? AssistantPendingStep.ConfirmTextLoad
                : AssistantPendingStep.ConfirmLoad,
            Destination = pending.Destination ?? first_place,
            DestinationItemIndex = null,
            DestinationOptions = [],
            RenamingIndex = null
        };
    }

    private Result<AssistantPendingOperation> CheckDestinationStep(string token, DateTimeOffset now)
    {
        if (ExpireIfNeeded(now))
        {
            return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
        }

        if (_pending is null)
        {
            return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
        }

        if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
        {
            return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
        }

        return _pending.Items.Any(item => item.NeedsDuplicateResolution)
            ? Result<AssistantPendingOperation>.Failure(AssistantErrors.DuplicateResolutionRequired)
            : Result<AssistantPendingOperation>.Success(_pending);
    }

    /// <summary>
    /// Consume la operación y devuelve los datos listos para escribir. La
    /// segunda llamada con el mismo token ya no encuentra nada pendiente.
    /// </summary>
    public Result<AssistantConfirmedLoad> Confirm(string token, DateTimeOffset now)
    {
        lock (_sync)
        {
            if (ExpireIfNeeded(now))
            {
                return Result<AssistantConfirmedLoad>.Failure(AssistantErrors.PendingExpired);
            }

            if (_pending is null)
            {
                return Result<AssistantConfirmedLoad>.Failure(AssistantErrors.NothingPending);
            }

            if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantConfirmedLoad>.Failure(AssistantErrors.InvalidToken);
            }

            if (_pending.Step is not (AssistantPendingStep.ConfirmLoad or AssistantPendingStep.ConfirmTextLoad)
                || _pending.Destination is null)
            {
                return Result<AssistantConfirmedLoad>.Failure(AssistantErrors.DestinationRequired);
            }

            var active_items = _pending.Items
                .Where(item => item.DuplicateAction != AssistantDuplicateAction.Skip)
                .ToArray();

            var confirmed = new AssistantConfirmedLoad(
                _pending.Token,
                active_items,
                _pending.Destination,
                now)
            {
                Photo = _pending.Photo
            };

            _last_destination_id = _pending.Destination.SpaceId;
            _pending = null;

            return Result<AssistantConfirmedLoad>.Success(confirmed);
        }
    }

    /// <summary>
    /// Cancela la operación. Si se pasa un token, debe coincidir para que un
    /// botón viejo no cancele una operación nueva.
    /// </summary>
    public Result<AssistantCancelOutcome> Cancel(string? token, DateTimeOffset now)
    {
        lock (_sync)
        {
            if (_pending is null)
            {
                return Result<AssistantCancelOutcome>.Success(AssistantCancelOutcome.NothingToCancel);
            }

            if (_pending.IsExpired(now))
            {
                ClearPhoto(_pending);
                _pending = null;
                return Result<AssistantCancelOutcome>.Success(AssistantCancelOutcome.Expired);
            }

            if (!string.IsNullOrWhiteSpace(token)
                && !string.Equals(token, _pending.Token, StringComparison.Ordinal))
            {
                return Result<AssistantCancelOutcome>.Failure(AssistantErrors.InvalidToken);
            }

            ClearPhoto(_pending);
            _pending = null;
            return Result<AssistantCancelOutcome>.Success(AssistantCancelOutcome.Cancelled);
        }
    }

    public void PruneExpired(DateTimeOffset now)
    {
        lock (_sync)
        {
            ExpireIfNeeded(now);
        }
    }

    private bool ExpireIfNeeded(DateTimeOffset now)
    {
        if (_pending is not null && _pending.IsExpired(now))
        {
            ClearPhoto(_pending);
            _pending = null;
            return true;
        }

        return false;
    }

    private Result<AssistantPendingOperation> CheckRenamable(string token, DateTimeOffset now)
    {
        if (ExpireIfNeeded(now))
        {
            return Result<AssistantPendingOperation>.Failure(AssistantErrors.PendingExpired);
        }

        if (_pending is null)
        {
            return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
        }

        if (!string.Equals(token, _pending.Token, StringComparison.Ordinal))
        {
            return Result<AssistantPendingOperation>.Failure(AssistantErrors.InvalidToken);
        }

        if (_pending.Step is not (AssistantPendingStep.ConfirmLoad or AssistantPendingStep.ConfirmTextLoad))
        {
            return Result<AssistantPendingOperation>.Failure(AssistantErrors.NothingPending);
        }

        return Result<AssistantPendingOperation>.Success(_pending);
    }

    private static string? NormalizeName(string? value)
    {
        var collapsed = string.Join(
            ' ',
            (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (collapsed.Length == 0 || collapsed.Length > AssistantCandidateValidator.maximum_name_length)
        {
            return null;
        }

        return collapsed;
    }

    /// <summary>La foto en memoria se borra apenas deja de hacer falta.</summary>
    private static void ClearPhoto(AssistantPendingOperation? pending)
    {
        if (pending?.Photo?.JpegBytes is { } bytes)
        {
            Array.Clear(bytes);
        }
    }

    private static AssistantConversationState PendingState(AssistantPendingOperation? pending) =>
        pending?.Step switch
        {
            AssistantPendingStep.ResolveDuplicates => AssistantConversationState.AwaitingDuplicateResolution,
            AssistantPendingStep.ChooseDestination => AssistantConversationState.AwaitingDestination,
            AssistantPendingStep.ConfirmLoad => AssistantConversationState.AwaitingConfirmation,
            AssistantPendingStep.ConfirmTextLoad => AssistantConversationState.AwaitingConfirmation,
            AssistantPendingStep.AskOptionalField => AssistantConversationState.AwaitingDetails,
            AssistantPendingStep.ChooseItemDestination => AssistantConversationState.AwaitingDestination,
            _ => AssistantConversationState.Idle
        };
}
