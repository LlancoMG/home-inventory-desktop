using HomeInventory.Application.Common;

namespace HomeInventory.Application.Assistant;

public static class AssistantErrors
{
    public static readonly Error NoItems = new(
        "Assistant.NoItems",
        "No hay artículos para cargar.",
        ErrorType.Validation);

    public static readonly Error TooManyItems = new(
        "Assistant.TooManyItems",
        $"Una carga puede incluir como máximo {AssistantConversation.maximum_items} artículos.",
        ErrorType.Validation);

    public static readonly Error OperationInProgress = new(
        "Assistant.OperationInProgress",
        "Ya hay una operación en curso. Enviá /cancelar para empezar de nuevo.",
        ErrorType.Conflict);

    public static readonly Error NothingPending = new(
        "Assistant.NothingPending",
        "No hay una operación pendiente.",
        ErrorType.NotFound);

    public static readonly Error PendingExpired = new(
        "Assistant.PendingExpired",
        "La operación venció. Volvé a empezar.",
        ErrorType.Validation);

    public static readonly Error InvalidToken = new(
        "Assistant.InvalidToken",
        "La opción ya no es válida.",
        ErrorType.Validation);

    public static readonly Error InvalidItemName = new(
        "Assistant.InvalidItemName",
        "El nombre no puede quedar vacío ni superar los 200 caracteres.",
        ErrorType.Validation);

    public static readonly Error DestinationRequired = new(
        "Assistant.DestinationRequired",
        "Elegí un destino antes de confirmar.",
        ErrorType.Validation);

    public static readonly Error InvalidLifetime = new(
        "Assistant.InvalidLifetime",
        "El tiempo de espera de la operación no es válido.",
        ErrorType.Validation);

    public static readonly Error NotAQuery = new(
        "Assistant.NotAQuery",
        "El mensaje no es una consulta de inventario.",
        ErrorType.Validation);

    public static readonly Error NoCategoriesAvailable = new(
        "Assistant.NoCategoriesAvailable",
        "No hay categorías disponibles en el inventario para cargar artículos.",
        ErrorType.Validation);

    public static readonly Error DuplicateResolutionRequired = new(
        "Assistant.DuplicateResolutionRequired",
        "Resolvé primero los artículos duplicados antes de elegir el destino.",
        ErrorType.Validation);

    public static readonly Error InvalidDuplicateIndex = new(
        "Assistant.InvalidDuplicateIndex",
        "La opción de duplicado ya no es válida.",
        ErrorType.Validation);

    public static readonly Error NoDestinationsAvailable = new(
        "Assistant.NoDestinationsAvailable",
        "No hay espacios disponibles en el hogar. Creá un espacio desde la app de escritorio antes de cargar por Telegram.",
        ErrorType.NotFound);

    public static readonly Error EditRequiresSingleLot = new(
        "Assistant.EditRequiresSingleLot",
        "El artículo tiene varios lotes; cambiá el vencimiento desde la app de escritorio.",
        ErrorType.Validation);

    public static readonly Error NoFoodItems = new(
        "Assistant.NoFoodItems",
        "No hay alimentos cargados en el inventario. Cargá algunos y volvé a intentar.",
        ErrorType.NotFound);

    public static readonly Error VoiceTooLong = new(
        "Assistant.VoiceTooLong",
        "La nota de voz supera el minuto. Enviá una más corta o escribí el pedido.",
        ErrorType.Validation);

    public static readonly Error VoiceUnavailable = new(
        "Assistant.VoiceUnavailable",
        "No pude descargar la nota de voz. Probá de nuevo o escribí el mensaje.",
        ErrorType.Unavailable);

    public static readonly Error VoiceNotUnderstood = new(
        "Assistant.VoiceNotUnderstood",
        "No pude transcribir la nota de voz. Probá de nuevo o escribí el mensaje.",
        ErrorType.Validation);

    public static readonly Error ItemQueryRequired = new(
        "Assistant.ItemQueryRequired",
        "Decime qué artículo querés eliminar o mover.",
        ErrorType.Validation);

    public static readonly Error DestinationQueryRequired = new(
        "Assistant.DestinationQueryRequired",
        "Decime a qué espacio querés mover el artículo.",
        ErrorType.Validation);

    public static readonly Error InvalidTelegramToken = new(
        "Assistant.InvalidTelegramToken",
        "El token del bot no tiene un formato válido.",
        ErrorType.Validation);

    public static readonly Error InvalidGeminiKey = new(
        "Assistant.InvalidGeminiKey",
        "La clave de Gemini no tiene un formato válido.",
        ErrorType.Validation);

    public static readonly Error InvalidModelName = new(
        "Assistant.InvalidModelName",
        "El nombre del modelo de Gemini no es válido.",
        ErrorType.Validation);

    public static readonly Error InvalidNotificationSchedule = new(
        "Assistant.InvalidNotificationSchedule",
        "La frecuencia de los avisos no es válida.",
        ErrorType.Validation);

    public static readonly Error MissingCredentials = new(
        "Assistant.MissingCredentials",
        "Cargá el token de Telegram y la clave de Gemini antes de probar la conexión.",
        ErrorType.Validation);

    public static readonly Error AssistantDisabled = new(
        "Assistant.Disabled",
        "El asistente está desactivado en Ajustes.",
        ErrorType.Conflict);

    public static readonly Error ChatNotAllowed = new(
        "Assistant.ChatNotAllowed",
        "Este chat no está autorizado. Pedí un código de vinculación en Ajustes.",
        ErrorType.Unauthorized);

    public static readonly Error GroupNotAllowed = new(
        "Assistant.GroupNotAllowed",
        "El asistente no responde en grupos o el mensaje no lo menciona.",
        ErrorType.Unauthorized);

    public static readonly Error PairingInvalid = new(
        "Assistant.PairingInvalid",
        "El código de vinculación no es válido.",
        ErrorType.Validation);

    public static readonly Error PairingExpired = new(
        "Assistant.PairingExpired",
        "El código de vinculación venció. Generá uno nuevo en Ajustes.",
        ErrorType.Validation);

    public static readonly Error PairingUsed = new(
        "Assistant.PairingUsed",
        "El código de vinculación ya fue usado. Generá uno nuevo en Ajustes.",
        ErrorType.Conflict);

    public static readonly Error PairingRateLimited = new(
        "Assistant.PairingRateLimited",
        "Demasiados intentos de vinculación. Esperá un minuto.",
        ErrorType.Validation);

    public static readonly Error RateLimited = new(
        "Assistant.RateLimited",
        "Alcanzaste el límite de uso del asistente. Esperá antes de reintentar.",
        ErrorType.Validation);

    public static readonly Error SettingsUnavailable = new(
        "Assistant.SettingsUnavailable",
        "No se pudo leer o guardar la configuración del asistente.",
        ErrorType.Unavailable);
}
