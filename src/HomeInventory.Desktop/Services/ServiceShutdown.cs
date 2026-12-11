namespace HomeInventory.Desktop.Services;

/// <summary>
/// Detiene varios servicios a la vez en el grupo de hilos (T-12.10). Así el cierre
/// tarda lo que el más lento y no la suma de todos, ninguna continuación vuelve al
/// hilo de la interfaz y un error en uno no impide detener los demás.
/// </summary>
public static class ServiceShutdown
{
    public static Task StopAllAsync(
        IEnumerable<(string Source, Func<ValueTask> Stop)> services,
        Action<string, Exception> log_error)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(log_error);

        return Task.WhenAll(services.Select(service => Task.Run(async () =>
        {
            try
            {
                await service.Stop();
            }
            catch (Exception exception)
            {
                log_error(service.Source, exception);
            }
        })));
    }
}
