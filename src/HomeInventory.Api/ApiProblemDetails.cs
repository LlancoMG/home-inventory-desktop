using HomeInventory.Application.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace HomeInventory.Api;

/// <summary>
/// Traduce los errores de aplicación a ProblemDetails (RFC 9457) con un
/// código estable para que el cliente móvil pueda reaccionar sin leer el texto.
/// </summary>
public static class ApiProblemDetails
{
    public static ProblemHttpResult FromError(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return TypedResults.Problem(
            title: TitleFor(error.Type),
            detail: error.Message,
            statusCode: StatusCodeFor(error.Type),
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code
            });
    }

    public static ProblemHttpResult FromStatusCode(int status_code, string? instance = null) =>
        TypedResults.Problem(
            title: TitleForStatus(status_code),
            detail: DetailForStatus(status_code),
            instance: instance,
            statusCode: status_code,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = $"Http.{status_code}"
            });

    public static int StatusCodeFor(ErrorType error_type) =>
        error_type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError
        };

    private static string TitleFor(ErrorType error_type) =>
        error_type switch
        {
            ErrorType.Validation => "Solicitud inválida",
            ErrorType.NotFound => "No encontrado",
            ErrorType.Conflict => "Conflicto",
            ErrorType.Unauthorized => "No autorizado",
            ErrorType.Unavailable => "Servicio no disponible",
            _ => "Error interno"
        };

    private static string TitleForStatus(int status_code) =>
        status_code switch
        {
            StatusCodes.Status400BadRequest => "Solicitud inválida",
            StatusCodes.Status401Unauthorized => "No autorizado",
            StatusCodes.Status403Forbidden => "Prohibido",
            StatusCodes.Status404NotFound => "No encontrado",
            StatusCodes.Status405MethodNotAllowed => "Método no permitido",
            StatusCodes.Status409Conflict => "Conflicto",
            StatusCodes.Status415UnsupportedMediaType => "Tipo de contenido no soportado",
            StatusCodes.Status422UnprocessableEntity => "Entidad no procesable",
            StatusCodes.Status429TooManyRequests => "Demasiadas solicitudes",
            StatusCodes.Status500InternalServerError => "Error interno",
            StatusCodes.Status503ServiceUnavailable => "Servicio no disponible",
            _ => "Error HTTP"
        };

    private static string DetailForStatus(int status_code) =>
        status_code switch
        {
            StatusCodes.Status400BadRequest => "La solicitud no es válida.",
            StatusCodes.Status401Unauthorized => "Se requiere autenticación.",
            StatusCodes.Status403Forbidden => "No tienes permiso para esta operación.",
            StatusCodes.Status404NotFound => "El recurso solicitado no existe.",
            StatusCodes.Status409Conflict => "El recurso cambió o entra en conflicto.",
            StatusCodes.Status500InternalServerError => "Ocurrió un error inesperado.",
            StatusCodes.Status503ServiceUnavailable => "El servicio externo no está disponible en este momento.",
            _ => $"La solicitud terminó con el estado HTTP {status_code}."
        };
}
