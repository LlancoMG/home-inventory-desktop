using HomeInventory.Application.Common;
using HomeInventory.Domain.Common;

namespace HomeInventory.Application.Notifications;

public static class AlertSettingsErrors
{
    public static readonly Error NotAuthenticated = new(
        "AlertSettings.NotAuthenticated",
        "La sesión no es válida.",
        ErrorType.Unauthorized);

    /// <summary>Convierte un error de dominio en el error de aplicación equivalente.</summary>
    public static Error FromDomainError(DomainError error) =>
        new(error.Code, error.Message, ErrorType.Validation);
}
