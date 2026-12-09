using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Sugiere comidas con los alimentos disponibles. Solo lee el inventario y llama
/// al modelo: no escribe nada ni abre una operación pendiente. Al modelo se le
/// envía únicamente nombre, cantidad, unidad y vencimiento de cada alimento, más
/// la fecha de hoy para que sepa qué vence pronto.
/// </summary>
public sealed class AssistantMealHandler
{
    public const int maximum_food_items = 80;
    public const int maximum_listed_expiring = 6;

    public const string empty_message =
        "ℹ️ <b>No hay alimentos con stock cargado.</b>\n" +
        "<i>Cargá algunos y volvé a pedir sugerencias con /comidas.</i>";

    private readonly IAssistantInventory _inventory;
    private readonly IAssistantModel _model;
    private readonly IClock _clock;

    public AssistantMealHandler(
        IAssistantInventory inventory,
        IAssistantModel model,
        IClock? clock = null)
    {
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _clock = clock ?? new SystemClock();
    }

    /// <summary>
    /// Pide sugerencias al modelo. Si <paramref name="text"/> pide priorizar lo
    /// que vence («recetas con lo que se vence»), cada comida debe usar algún
    /// alimento por vencer y la respuesta los destaca.
    /// </summary>
    public async Task<Result<IReadOnlyList<AssistantReply>>> SuggestAsync(
        string? text = null,
        CancellationToken cancellation_token = default)
    {
        var food_result = await _inventory.ListFoodItemsAsync(
            maximum_food_items,
            cancellation_token);
        if (food_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(food_result.Error!);
        }

        var items = food_result.Value!;
        if (items.Count == 0)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(empty_message)
            ]);
        }

        var today = DateOnly.FromDateTime(_clock.UtcNow.ToLocalTime().DateTime);
        var options = new AssistantMealOptions(
            today,
            AssistantMealPlanner.PrioritizesExpiring(text));
        var expiring = items
            .Where(item => item.ExpiryDate is { } expiry
                && expiry.DayNumber - today.DayNumber <= options.ExpiringWithinDays)
            .OrderBy(item => item.ExpiryDate)
            .ToArray();

        var suggestion_result = await _model.SuggestMealsAsync(
            items,
            options,
            cancellation_token);
        if (suggestion_result.IsFailure)
        {
            return Result<IReadOnlyList<AssistantReply>>.Failure(
                suggestion_result.Error!);
        }

        var suggestions = suggestion_result.Value!.Suggestions;
        if (suggestions.Count == 0)
        {
            return Result<IReadOnlyList<AssistantReply>>.Success([
                new AssistantReply(
                    AssistantText.Title(AssistantText.icon_info, "No se me ocurrieron comidas con lo que hay") + "\n" +
                    AssistantText.Hint("Probá cargar más ingredientes."))
            ]);
        }

        return Result<IReadOnlyList<AssistantReply>>.Success(
            AssistantMessageChunker.Split(BuildReply(suggestions, options, expiring)));
    }

    private static AssistantReply BuildReply(
        IReadOnlyList<AssistantMealSuggestion> suggestions,
        AssistantMealOptions options,
        IReadOnlyList<AssistantFoodItem> expiring)
    {
        var lines = new List<string>
        {
            AssistantText.Title(
                AssistantText.icon_meal,
                options.PrioritizeExpiring
                    ? "Comidas para aprovechar lo que vence"
                    : "Con lo que hay en casa podés preparar")
        };

        if (options.PrioritizeExpiring)
        {
            lines.Add(string.Empty);
            if (expiring.Count == 0)
            {
                lines.Add(AssistantText.Hint(
                    $"No hay nada que venza en los próximos {options.ExpiringWithinDays} días; te propongo comidas con lo que hay."));
            }
            else
            {
                lines.Add($"⏰ {AssistantText.Bold("Por vencer")}");
                foreach (var item in expiring.Take(maximum_listed_expiring))
                {
                    lines.Add(
                        $"• {AssistantText.Escape(item.Name)} — " +
                        AssistantText.Escape(AssistantExpiryHandler.DescribeExpiry(item.ExpiryDate!.Value, options.Today)));
                }

                if (expiring.Count > maximum_listed_expiring)
                {
                    lines.Add(AssistantText.Hint(
                        $"…y {AssistantText.Count(expiring.Count - maximum_listed_expiring, "otro", "otros")}."));
                }
            }
        }

        var expiring_names = expiring
            .Select(item => NormalizeName(item.Name))
            .ToHashSet(StringComparer.Ordinal);

        for (var index = 0; index < suggestions.Count; index++)
        {
            var suggestion = suggestions[index];
            lines.Add(string.Empty);
            lines.Add($"{index + 1}. {AssistantText.Bold(suggestion.Name)}");
            lines.Add(AssistantText.Escape(suggestion.Description));

            if (suggestion.Uses.Count > 0)
            {
                var uses = suggestion.Uses.Select(use =>
                    IsExpiring(use, expiring_names)
                        ? $"{AssistantText.Escape(use)} ⏰"
                        : AssistantText.Escape(use));
                lines.Add("🥕 Usa: " + string.Join(", ", uses));
            }

            if (suggestion.OptionalExtras.Count > 0)
            {
                lines.Add(
                    "➕ Opcional: " +
                    AssistantText.Escape(string.Join(", ", suggestion.OptionalExtras)));
            }
        }

        if (expiring.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add(AssistantText.Hint("⏰ marca los ingredientes que vencen pronto."));
        }

        return new AssistantReply(string.Join('\n', lines));
    }

    private static bool IsExpiring(string use, HashSet<string> expiring_names)
    {
        var normalized = NormalizeName(use);
        return normalized.Length > 0
            && expiring_names.Any(name =>
                normalized.Contains(name, StringComparison.Ordinal)
                || name.Contains(normalized, StringComparison.Ordinal));
    }

    private static string NormalizeName(string value) =>
        AssistantTextNormalizer.ForComparison(value);
}
