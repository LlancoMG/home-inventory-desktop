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
    decimal Confidence = 0m,
    AssistantBoundingBox? Box = null);

/// <summary>
/// Recuadro de un artículo dentro de la foto, en la escala 0–1000 que usa
/// Gemini (<c>[ymin, xmin, ymax, xmax]</c>). Sirve para recortar la foto y
/// guardar solo el artículo.
/// </summary>
public sealed record AssistantBoundingBox(int Top, int Left, int Bottom, int Right)
{
    public const int scale = 1000;
    public const int minimum_side = 20;

    /// <summary>
    /// Ajusta los valores a la escala y descarta recuadros invertidos o
    /// demasiado chicos para ser útiles.
    /// </summary>
    public static AssistantBoundingBox? TryCreate(int top, int left, int bottom, int right)
    {
        top = Math.Clamp(top, 0, scale);
        left = Math.Clamp(left, 0, scale);
        bottom = Math.Clamp(bottom, 0, scale);
        right = Math.Clamp(right, 0, scale);
        if (bottom - top < minimum_side || right - left < minimum_side)
        {
            return null;
        }

        return new AssistantBoundingBox(top, left, bottom, right);
    }
}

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
