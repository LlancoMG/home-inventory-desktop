using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Puerto de interpretación de texto y visión. La implementación concreta
/// envía solo la consulta o la imagen puntual; nunca la base ni identificadores
/// internos. El orquestador valida todo lo que devuelve.
/// </summary>
public interface IAssistantModel
{
    Task<Result<AssistantInterpretation>> InterpretAsync(
        string text,
        CancellationToken cancellation_token = default);

    Task<Result<AssistantPhotoAnalysis>> AnalyzePhotoAsync(
        AssistantPhotoContent photo,
        CancellationToken cancellation_token = default);

    Task<Result<AssistantMealSuggestions>> SuggestMealsAsync(
        IReadOnlyList<AssistantFoodItem> items,
        AssistantMealOptions? options = null,
        CancellationToken cancellation_token = default);

    Task<Result<string>> TranscribeAudioAsync(
        AssistantAudioContent audio,
        CancellationToken cancellation_token = default);
}
