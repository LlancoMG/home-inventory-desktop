using HomeInventory.Api;
using HomeInventory.Application.Common;
using Xunit;

namespace HomeInventory.Api.Tests;

public sealed class ApiProblemDetailsTests
{
    [Theory]
    [InlineData(ErrorType.Validation, 400, "Solicitud inválida")]
    [InlineData(ErrorType.NotFound, 404, "No encontrado")]
    [InlineData(ErrorType.Conflict, 409, "Conflicto")]
    [InlineData(ErrorType.Unauthorized, 401, "No autorizado")]
    [InlineData(ErrorType.Unavailable, 503, "Servicio no disponible")]
    public void FromError_MapsErrorTypeToStatusCode(
        ErrorType error_type,
        int expected_status,
        string expected_title)
    {
        var result = ApiProblemDetails.FromError(new Error(
            "Test.Code",
            "Mensaje de prueba",
            error_type));

        Assert.Equal(expected_status, result.StatusCode);
        Assert.Equal(expected_title, result.ProblemDetails.Title);
        Assert.Equal("Mensaje de prueba", result.ProblemDetails.Detail);
        Assert.Equal("Test.Code", result.ProblemDetails.Extensions["code"]);
    }

    [Fact]
    public void FromError_WithUnknownType_ReturnsInternalServerError()
    {
        var result = ApiProblemDetails.FromError(new Error(
            "Test.Unknown",
            "Mensaje de prueba",
            (ErrorType)99));

        Assert.Equal(500, result.StatusCode);
        Assert.Equal("Error interno", result.ProblemDetails.Title);
    }

    [Fact]
    public void FromError_WithNull_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ApiProblemDetails.FromError(null!));
    }

    [Theory]
    [InlineData(400, "Solicitud inválida", "La solicitud no es válida.")]
    [InlineData(401, "No autorizado", "Se requiere autenticación.")]
    [InlineData(403, "Prohibido", "No tienes permiso para esta operación.")]
    [InlineData(404, "No encontrado", "El recurso solicitado no existe.")]
    [InlineData(405, "Método no permitido", "La solicitud terminó con el estado HTTP 405.")]
    [InlineData(409, "Conflicto", "El recurso cambió o entra en conflicto.")]
    [InlineData(415, "Tipo de contenido no soportado", "La solicitud terminó con el estado HTTP 415.")]
    [InlineData(422, "Entidad no procesable", "La solicitud terminó con el estado HTTP 422.")]
    [InlineData(429, "Demasiadas solicitudes", "La solicitud terminó con el estado HTTP 429.")]
    [InlineData(500, "Error interno", "Ocurrió un error inesperado.")]
    [InlineData(503, "Servicio no disponible", "El servicio externo no está disponible en este momento.")]
    [InlineData(418, "Error HTTP", "La solicitud terminó con el estado HTTP 418.")]
    public void FromStatusCode_MapsTitleAndDetail(
        int status_code,
        string expected_title,
        string expected_detail)
    {
        var result = ApiProblemDetails.FromStatusCode(status_code, "/api/v1/items/1");

        Assert.Equal(status_code, result.StatusCode);
        Assert.Equal(expected_title, result.ProblemDetails.Title);
        Assert.Equal(expected_detail, result.ProblemDetails.Detail);
        Assert.Equal("/api/v1/items/1", result.ProblemDetails.Instance);
        Assert.Equal($"Http.{status_code}", result.ProblemDetails.Extensions["code"]);
    }
}
