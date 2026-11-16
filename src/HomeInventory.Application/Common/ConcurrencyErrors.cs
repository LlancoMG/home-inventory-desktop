namespace HomeInventory.Application.Common;

/// <summary>
/// Errores de concurrencia optimista. La API los traduce a 409 Conflict para
/// que el cliente vuelva a cargar el recurso antes de reintentar.
/// </summary>
public static class ConcurrencyErrors
{
    public static readonly Error VersionMismatch = new(
        "Concurrency.VersionMismatch",
        "El recurso cambió desde que lo cargaste. Vuelve a cargarlo e inténtalo de nuevo.",
        ErrorType.Conflict);
}
