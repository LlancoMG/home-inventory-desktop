using System.Globalization;
using HomeInventory.Application.Common;
using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Responde consultas de ubicación y stock sin escribir nada. Primero usa la
/// ruta determinista; si no alcanza, pide al modelo una consulta y sinónimos y
/// vuelve a buscar. Los botones guardan tokens opacos en memoria.
/// </summary>
public sealed class AssistantQueryHandler
{
    public const int maximum_matches = 5;
    public const string callback_prefix = "match:";
    public static readonly TimeSpan match_lifetime = TimeSpan.FromMinutes(10);

    public const string help_text =
        "👋 <b>¿Qué puedo hacer por vos?</b>\n" +
        "\n" +
        "🔎 <b>Buscar</b>\n" +
        "• «¿Dónde está el taladro?» o /buscar taladro\n" +
        "• «¿Cuánta leche queda?» o /stock leche\n" +
        "• 📅 «¿Qué está por vencer?» o /vencimientos\n" +
        "• 🔔 «Mandame los avisos» o /avisos: los ves ahora, sin esperar el horario\n" +
        "\n" +
        "➕ <b>Cargar</b>\n" +
        "• 📸 Mandá una foto del artículo o de la compra\n" +
        "• ✍️ «Guardá 2 leches en la heladera» o /nuevo leche\n" +
        "• 🧺 Varios juntos: «Guardá leche, arroz y fideos»; elegís un lugar para todo o el de cada uno\n" +
        "\n" +
        "🛠️ <b>Modificar</b>\n" +
        "• 🚚 «Mové el taladro a la caja 2»\n" +
        "• 🗑️ «Eliminá la leche»\n" +
        "\n" +
        "🤝 <b>Préstamos</b>\n" +
        "• «Prestale el taladro a Juan por una semana» o /prestar taladro\n" +
        "• «¿Qué tengo prestado?» o /prestamos\n" +
        "• ↩️ «Juan me devolvió el taladro» o /devolver taladro\n" +
        "\n" +
        "🍽️ <b>Ideas de comidas</b>: /comidas o «recetas con lo que vence»\n" +
        "🔔 Cada mañana te mando un resumen de vencimientos y stock bajo.\n" +
        "🎙️ También entiendo notas de voz con cualquiera de estos pedidos.\n" +
        "\n" +
        "<i>Antes de guardar, mover, eliminar, prestar o registrar una devolución siempre te pido confirmación.</i>";

    public const string photo_help_text =
        "📸 <b>Cargar con una foto</b>\n" +
        "Mandame una foto del artículo, la etiqueta o la compra y te muestro lo que detecté antes de guardar.\n" +
        "<i>También podés empezar con /cargar.</i>";

    private readonly IAssistantInventory _inventory;
    private readonly IAssistantModel _model;
    private readonly IClock _clock;
    private readonly AssistantQueryStore _store;

    public AssistantQueryHandler(
        IAssistantInventory inventory,
        IAssistantModel model,
        IClock clock,
        AssistantQueryStore? store = null)
    {
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _store = store ?? new AssistantQueryStore();
    }

    public bool CanHandle(string? text)
    {
        var command = AssistantIntentParser.Parse(text);
        if (command.IsCommand)
        {
            return command.Intent is AssistantIntent.FindItem or AssistantIntent.CheckStock;
        }

        return command.HasArgument;
    }

    /// <summary>
    /// Avisos pendientes a pedido («/avisos», «mandame los avisos»): el mismo
    /// resumen que llega con el horario, sin esperarlo y sin cambiar ese envío.
    /// </summary>
    public async Task<Result<AssistantReply>> AnswerNotificationsAsync(
        CancellationToken cancellation_token = default)
    {
        var result = await _inventory.ListNotificationsAsync(cancellation_token);
        if (result.IsFailure)
        {
            return Result<AssistantReply>.Failure(result.Error!);
        }

        var message = AssistantNotificationDigest.BuildMessage(result.Value!, "Tus avisos pendientes")
            ?? $"{AssistantText.Title("🔔", "No tenés avisos pendientes")}\nNo hay vencimientos, faltantes ni préstamos para revisar.";
        return Result<AssistantReply>.Success(new AssistantReply(message));
    }

    public async Task<Result<AssistantReply>> AnswerAsync(
        long chat_id,
        string text,
        CancellationToken cancellation_token = default)
    {
        var command = AssistantIntentParser.Parse(text);
        if (command.IsCommand &&
            command.Intent is not (AssistantIntent.FindItem or AssistantIntent.CheckStock))
        {
            return Result<AssistantReply>.Failure(AssistantErrors.NotAQuery);
        }

        var intent_is_explicit =
            command.Intent is AssistantIntent.FindItem or AssistantIntent.CheckStock;
        var intent = intent_is_explicit
            ? command.Intent
            : AssistantQueryPlanner.DetectIntent(command.Argument);
        var query = AssistantQueryPlanner.ExtractQuery(command.Argument);
        List<AssistantItemMatch>? matches = null;

        if (query.Length > 0)
        {
            var search = await _inventory.SearchAsync(query, cancellation_token);
            if (search.IsFailure)
            {
                return Result<AssistantReply>.Failure(search.Error!);
            }

            matches = search.Value!.ToList();
        }

        if (command.IsCommand && query.Length == 0)
        {
            return Result<AssistantReply>.Success(new AssistantReply(
                intent == AssistantIntent.CheckStock
                    ? AssistantText.Question("¿De qué artículo querés saber el stock?") +
                      "\n" + AssistantText.Hint("Ejemplo: /stock leche")
                    : AssistantText.Question("¿Qué artículo querés buscar?") +
                      "\n" + AssistantText.Hint("Ejemplo: /buscar taladro")));
        }

        Error? model_error = null;
        if (matches is null || matches.Count == 0)
        {
            var interpretation = await _model.InterpretAsync(text, cancellation_token);
            var interpreted = interpretation.IsSuccess ? interpretation.Value : null;
            model_error = interpretation.IsFailure ? interpretation.Error : null;
            if (interpreted is null)
            {
                if (query.Length == 0)
                {
                    return Result<AssistantReply>.Success(
                        new AssistantReply(help_text));
                }
            }
            else if (interpreted.Intent == AssistantIntent.LoadFromPhoto)
            {
                return Result<AssistantReply>.Success(
                    new AssistantReply(photo_help_text));
            }
            else if (interpreted.Intent is not (AssistantIntent.FindItem or AssistantIntent.CheckStock))
            {
                return Result<AssistantReply>.Success(
                    new AssistantReply(help_text));
            }
            else
            {
                // Un comando explícito (/buscar o /stock) no cambia de intención
                // por lo que diga el modelo; el texto libre sí puede refinarse.
                if (!intent_is_explicit)
                {
                    intent = interpreted.Intent;
                }

                var candidates = new List<string>();
                AddCandidate(candidates, interpreted.Query);
                foreach (var term in interpreted.Terms)
                {
                    AddCandidate(candidates, term);
                }

                foreach (var candidate in candidates)
                {
                    if (string.Equals(
                        candidate,
                        query,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var search = await _inventory.SearchAsync(
                        candidate,
                        cancellation_token);
                    if (search.IsFailure)
                    {
                        return Result<AssistantReply>.Failure(search.Error!);
                    }

                    if (search.Value!.Count > 0)
                    {
                        matches = search.Value.ToList();
                        query = candidate;
                        break;
                    }
                }

                if (matches is null && query.Length == 0)
                {
                    query = interpreted.Query.Trim();
                }
            }
        }

        var reply = BuildReply(chat_id, intent, query, matches ?? []);
        if ((matches is null || matches.Count == 0) && IsServiceProblem(model_error))
        {
            // Sin coincidencias y sin Gemini, «No encontré» engaña: puede estar
            // cargado con otro nombre. Se avisa el motivo (cuota, red, clave),
            // como pide ADR-023, para que el usuario reintente o revise Ajustes.
            reply = reply with
            {
                Text = reply.Text + "\n" +
                       AssistantText.Hint(
                           $"⏳ No pude consultar a Gemini, así que solo busqué el texto tal cual. {model_error!.Message}")
            };
        }

        return Result<AssistantReply>.Success(reply);
    }

    private static bool IsServiceProblem(Error? error) =>
        error is not null &&
        (error.Code == AssistantModelErrors.RateLimited.Code ||
         error.Code == AssistantModelErrors.Unavailable.Code ||
         error.Code == AssistantModelErrors.Timeout.Code ||
         error.Code == AssistantModelErrors.Unauthorized.Code ||
         error.Code == AssistantModelErrors.ModelNotFound.Code);

    public Task<Result<AssistantReply>> SelectAsync(
        long chat_id,
        string? callback_data,
        CancellationToken cancellation_token = default)
    {
        cancellation_token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(callback_data) ||
            !callback_data.StartsWith(callback_prefix, StringComparison.Ordinal))
        {
            return Task.FromResult(
                Result<AssistantReply>.Failure(AssistantErrors.InvalidToken));
        }

        var token = callback_data[callback_prefix.Length..];
        if (!_store.TryResolve(
            chat_id,
            token,
            _clock.UtcNow,
            out var match,
            out var intent))
        {
            return Task.FromResult(
                Result<AssistantReply>.Failure(AssistantErrors.InvalidToken));
        }

        return Task.FromResult(
            Result<AssistantReply>.Success(BuildDetail(match, intent)));
    }


    private AssistantReply BuildReply(
        long chat_id,
        AssistantIntent intent,
        string query,
        IReadOnlyList<AssistantItemMatch> matches)
    {
        if (matches.Count == 0)
        {
            _store.Remove(chat_id);
            var title = query.Length == 0
                ? "No encontré coincidencias"
                : $"No encontré «{query}»";
            return new AssistantReply(
                $"{AssistantText.Title(AssistantText.icon_search, title)}\n" +
                "Probá con otro nombre o un sinónimo.\n" +
                AssistantText.Hint("Si todavía no está cargado, usá /cargar y mandame una foto, o escribí «Guardá … en …»."));
        }

        var visible = matches.Take(maximum_matches).ToArray();
        if (visible.Length == 1)
        {
            _store.Remove(chat_id);
            return BuildDetail(visible[0], intent);
        }

        var session = _store.Remember(
            chat_id,
            intent,
            visible,
            _clock.UtcNow,
            match_lifetime);
        var lines = new List<string>
        {
            AssistantText.Title(
                AssistantText.icon_search,
                matches.Count > maximum_matches
                    ? $"Encontré {matches.Count} coincidencias (muestro {maximum_matches})"
                    : $"Encontré {visible.Length} coincidencias"),
            string.Empty
        };
        for (var index = 0; index < session.Matches.Count; index++)
        {
            var match = session.Matches[index].Item;
            var loan_note = match.OpenLoans.Count == 0
                ? string.Empty
                : $" · {AssistantText.icon_loan} prestado a " +
                    AssistantText.Escape(string.Join(", ", match.OpenLoans.Select(loan => loan.ContactName).Distinct()));
            lines.Add(
                $"{index + 1}. {AssistantText.Bold(match.Name)} — " +
                AssistantText.Escape(AssistantText.Quantity(match.TotalQuantity, match.Unit)) + loan_note);
            lines.Add($"    {AssistantText.icon_location} {AssistantText.Path(match.LocationPath)}");
        }

        lines.Add(string.Empty);
        lines.Add(AssistantText.Question("¿Cuál querés ver?"));
        var buttons = session.Matches
            .Select(entry => AssistantText.Option(
                ButtonLabel(entry.Item),
                callback_prefix + entry.Token))
            .ToArray();
        return new AssistantReply(string.Join('\n', lines))
        {
            Buttons = buttons
        };
    }

    private static AssistantReply BuildDetail(
        AssistantItemMatch match,
        AssistantIntent intent)
    {
        var lines = new List<string>
        {
            AssistantText.Title(AssistantText.icon_item, match.Name),
            string.Empty,
            $"{AssistantText.icon_location} Ubicación: {AssistantText.BoldPath(match.LocationPath)}",
            AssistantText.Field(
                AssistantText.icon_quantity,
                "Cantidad",
                AssistantText.Quantity(match.TotalQuantity, match.Unit)),
            AssistantText.Field(AssistantText.icon_category, "Categoría", match.CategoryName)
        };

        if (intent == AssistantIntent.CheckStock)
        {
            lines.Add(string.Empty);
            if (match.Lots.Count == 0)
            {
                lines.Add($"{AssistantText.icon_lots} Sin lotes registrados.");
            }
            else
            {
                lines.Add($"{AssistantText.icon_lots} {AssistantText.Bold("Lotes")}");
                foreach (var lot in match.Lots)
                {
                    var expiry = lot.ExpiryDate is { } date
                        ? $" · {AssistantText.icon_expiry} vence {FormatDate(date)}"
                        : string.Empty;
                    lines.Add(
                        $"• {AssistantText.Escape(AssistantText.Quantity(lot.Quantity, match.Unit))} en " +
                        $"{AssistantText.Path(lot.SpacePath)}{expiry}");
                }
            }
        }

        if (match.OpenLoans.Count > 0)
        {
            lines.Add(string.Empty);
            foreach (var loan in match.OpenLoans)
            {
                lines.Add(
                    $"{AssistantText.icon_loan} {AssistantText.Bold("Prestado")}: " +
                    $"{AssistantText.Escape(AssistantText.Quantity(loan.Quantity, loan.Unit))} a " +
                    $"{AssistantText.Bold(loan.ContactName)}");
                lines.Add($"    {AssistantLoanReturnHandler.DescribeDueDate(loan)}");
            }
        }

        if (match.IsLowStock)
        {
            lines.Add(string.Empty);
            lines.Add(
                $"{AssistantText.icon_low_stock} {AssistantText.Bold("Stock bajo")}: el mínimo es " +
                $"{AssistantText.Escape(AssistantText.Quantity(match.MinimumStock, match.Unit))}.");
        }

        return new AssistantReply(string.Join('\n', lines));
    }

    private static void AddCandidate(List<string> candidates, string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) ||
            candidates.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        candidates.Add(trimmed);
    }

    private static string ButtonLabel(AssistantItemMatch match)
    {
        var last_segment = match.LocationPath
            .Split('>', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault();
        var label = string.IsNullOrEmpty(last_segment)
            ? match.Name
            : $"{match.Name} · {last_segment}";
        return Shorten(label, 40);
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

    private static string FormatDate(DateOnly date) =>
        date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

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
}
