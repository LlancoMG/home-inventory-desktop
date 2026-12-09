namespace HomeInventory.Infrastructure.Telegram;

/// <summary>
/// Persistencia del último <c>update_id</c> procesado. Se mantiene fuera de la
/// base para no agregar tablas ni migraciones.
/// </summary>
public interface ITelegramUpdateStore
{
    Task<long?> GetLastUpdateIdAsync(
        CancellationToken cancellation_token = default);

    Task SaveLastUpdateIdAsync(
        long update_id,
        CancellationToken cancellation_token = default);
}
