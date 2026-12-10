namespace HomeInventory.Desktop.Services;

/// <summary>
/// Qué ve el usuario ante un error no controlado (T-12.02): un mensaje amable
/// sin detalle técnico, que va al registro. Mientras un aviso está abierto no
/// se apila otro, para que una cadena de errores no llene la pantalla.
/// </summary>
public sealed class UnhandledErrorPolicy
{
    public const string title = "Inventario del Hogar";

    public const string user_message =
        "Ocurrió un error inesperado y la acción no se completó.\n\n" +
        "La app sigue abierta. Si algo deja de responder, ciérrala y vuelve a abrirla: tus datos están guardados.\n\n" +
        "El detalle técnico quedó en Configuración › Registro de errores.";

    private int _open_notices;

    public static string BuildStartupMessage(Exception exception, string? logs_directory)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var where = string.IsNullOrWhiteSpace(logs_directory)
            ? "el registro de errores"
            : $"el registro de errores en {logs_directory}";
        return $"No se pudo iniciar la aplicación.\n\n{LogRedactor.Redact(exception.Message)}\n\nEl detalle quedó en {where}.";
    }

    /// <summary>
    /// Registra el error y muestra el aviso con <paramref name="show_notice"/>
    /// si no hay otro abierto. Devuelve <c>true</c> si se mostró.
    /// </summary>
    public bool Report(string source, Exception exception, Action<string> show_notice)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(show_notice);
        AppLog.Error(source, exception);
        if (Interlocked.Increment(ref _open_notices) > 1)
        {
            Interlocked.Decrement(ref _open_notices);
            return false;
        }

        try
        {
            show_notice(user_message);
            return true;
        }
        finally
        {
            Interlocked.Decrement(ref _open_notices);
        }
    }
}
