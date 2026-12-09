using HomeInventory.Domain.Items;

namespace HomeInventory.Application.Assistant;

public sealed record AssistantInterpretation(
    AssistantIntent Intent,
    string Query,
    IReadOnlyList<string>? Synonyms = null)
{
    public IReadOnlyList<string> Terms => Synonyms ?? [];
}

public sealed record AssistantPhotoContent(byte[] JpegBytes, string MimeType);

public sealed record AssistantDetectedItem(
    string Name,
    string? CategoryName,
    string? Brand,
    decimal? Quantity,
    string? Unit,
    DateOnly? ExpiryDate = null,
    string? Barcode = null,
    IReadOnlyDictionary<string, string>? Attributes = null,
    decimal Confidence = 0m);

public sealed record AssistantPhotoAnalysis(IReadOnlyList<AssistantDetectedItem> Items);

public sealed record AssistantMealSuggestion(
    string Name,
    string Description,
    IReadOnlyList<string> Uses,
    IReadOnlyList<string> OptionalExtras);

public sealed record AssistantMealSuggestions(
    IReadOnlyList<AssistantMealSuggestion> Suggestions);

/// <summary>
/// Contexto del pedido de comidas: la fecha de hoy para que el modelo calcule
/// cuánto falta para cada vencimiento y si el usuario pidió priorizar lo que
/// vence pronto (dentro de <see cref="ExpiringWithinDays"/>).
/// </summary>
public sealed record AssistantMealOptions(
    DateOnly Today,
    bool PrioritizeExpiring,
    int ExpiringWithinDays = AssistantMealOptions.default_expiring_within_days)
{
    public const int default_expiring_within_days = 7;
}
