using HomeInventory.Application.Common;
using HomeInventory.Domain.Common;

namespace HomeInventory.Application.Notifications;

public static class NotificationErrors
{
    public static readonly Error NotAuthenticated = new(
        "Notification.NotAuthenticated",
        "La sesión no es válida.",
        ErrorType.Unauthorized);

    public static readonly Error NotFound = new(
        "Notification.NotFound",
        "No se encontró la notificación.",
        ErrorType.NotFound);

    /// <summary>Convierte un error de dominio en el error de aplicación equivalente.</summary>
    public static Error FromDomainError(DomainError error) =>
        error.Code switch
        {
            "Notification.NotActive" => new Error(error.Code, error.Message, ErrorType.Conflict),
            _ => new Error(error.Code, error.Message, ErrorType.Validation)
        };
}
