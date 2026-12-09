using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

/// <summary>
/// Errores estables del puerto <see cref="IAssistantModel"/>. El orquestador los
/// traduce a mensajes del chat; nunca incluyen la clave ni el contenido enviado.
/// </summary>
public static class AssistantModelErrors
{
    public static readonly Error TextEmpty = new(
        "AssistantModel.TextEmpty",
        "El mensaje no tiene texto para interpretar.",
        ErrorType.Validation);

    public static readonly Error TextTooLong = new(
        "AssistantModel.TextTooLong",
        "El mensaje es demasiado largo para interpretarlo.",
        ErrorType.Validation);

    public static readonly Error PhotoEmpty = new(
        "AssistantModel.PhotoEmpty",
        "La foto está vacía.",
        ErrorType.Validation);

    public static readonly Error PhotoTooLarge = new(
        "AssistantModel.PhotoTooLarge",
        "La foto supera el límite de 20 MB.",
        ErrorType.Validation);

    public static readonly Error PhotoUnsupported = new(
        "AssistantModel.PhotoUnsupported",
        "El archivo no es una imagen compatible.",
        ErrorType.Validation);

    public static readonly Error AudioEmpty = new(
        "AssistantModel.AudioEmpty",
        "La nota de voz está vacía.",
        ErrorType.Validation);

    public static readonly Error AudioTooLarge = new(
        "AssistantModel.AudioTooLarge",
        "La nota de voz supera el límite de 20 MB.",
        ErrorType.Validation);

    public static readonly Error AudioUnsupported = new(
        "AssistantModel.AudioUnsupported",
        "El archivo no es una nota de voz compatible.",
        ErrorType.Validation);

    public static readonly Error Unauthorized = new(
        "AssistantModel.Unauthorized",
        "La clave de Gemini no es válida o fue revocada.",
        ErrorType.Unauthorized);

    public static readonly Error RateLimited = new(
        "AssistantModel.RateLimited",
        "Gemini limitó las solicitudes. Esperá un momento y volvé a intentar.",
        ErrorType.Unavailable);

    public static readonly Error Unavailable = new(
        "AssistantModel.Unavailable",
        "No se pudo conectar con Gemini.",
        ErrorType.Unavailable);

    public static readonly Error Timeout = new(
        "AssistantModel.Timeout",
        "Gemini tardó demasiado en responder.",
        ErrorType.Unavailable);

    public static readonly Error Blocked = new(
        "AssistantModel.Blocked",
        "El modelo no pudo analizar el contenido. Probá con otro texto o foto.",
        ErrorType.Validation);

    public static readonly Error InvalidResponse = new(
        "AssistantModel.InvalidResponse",
        "El modelo devolvió una respuesta que no se pudo interpretar.",
        ErrorType.Unavailable);

    public static readonly Error ModelNotFound = new(
        "AssistantModel.ModelNotFound",
        "El modelo de Gemini configurado no está disponible.",
        ErrorType.NotFound);

    public static readonly Error Rejected = new(
        "AssistantModel.Rejected",
        "Gemini rechazó la solicitud.",
        ErrorType.Validation);

    public static readonly Error MealItemsEmpty = new(
        "AssistantModel.MealItemsEmpty",
        "No hay alimentos para sugerir comidas.",
        ErrorType.Validation);
}
