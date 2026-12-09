using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

public static class TelegramErrors
{
    public static readonly Error Unauthorized = new(
        "Telegram.Unauthorized",
        "El token del bot no es válido o fue revocado.",
        ErrorType.Unauthorized);

    public static readonly Error Conflict = new(
        "Telegram.Conflict",
        "Otra instancia está usando el mismo bot. Se detuvo el long polling.",
        ErrorType.Conflict);

    public static readonly Error RateLimited = new(
        "Telegram.RateLimited",
        "Telegram limitó las solicitudes. Hay que esperar antes de reintentar.",
        ErrorType.Unavailable);

    public static readonly Error Unavailable = new(
        "Telegram.Unavailable",
        "No se pudo conectar con Telegram.",
        ErrorType.Unavailable);

    public static readonly Error InvalidResponse = new(
        "Telegram.InvalidResponse",
        "Telegram devolvió una respuesta inesperada.",
        ErrorType.Unavailable);

    public static readonly Error Rejected = new(
        "Telegram.Rejected",
        "Telegram rechazó la operación.",
        ErrorType.Validation);

    public static readonly Error MessageEmpty = new(
        "Telegram.MessageEmpty",
        "El mensaje no puede estar vacío.",
        ErrorType.Validation);

    public static readonly Error MessageTooLong = new(
        "Telegram.MessageTooLong",
        "El mensaje supera el límite de 4096 caracteres de Telegram.",
        ErrorType.Validation);

    public static readonly Error CallbackDataTooLong = new(
        "Telegram.CallbackDataTooLong",
        "Un botón supera el límite de 64 bytes de Telegram.",
        ErrorType.Validation);

    public static readonly Error FileTooLarge = new(
        "Telegram.FileTooLarge",
        "La foto supera el límite de 20 MB.",
        ErrorType.Validation);

    public static readonly Error FileNotFound = new(
        "Telegram.FileNotFound",
        "La foto ya no está disponible en Telegram.",
        ErrorType.NotFound);
}
