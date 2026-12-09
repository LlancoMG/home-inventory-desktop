namespace HomeInventory.Infrastructure.Telegram;

/// <summary>
/// Implementación en memoria para pruebas y para el valor inicial del gateway.
/// </summary>
public sealed class InMemoryTelegramUpdateStore : ITelegramUpdateStore
{
    private long? _last_update_id;

    public Task<long?> GetLastUpdateIdAsync(
        CancellationToken cancellation_token = default) =>
        Task.FromResult(_last_update_id);

    public Task SaveLastUpdateIdAsync(
        long update_id,
        CancellationToken cancellation_token = default)
    {
        _last_update_id = update_id;
        return Task.CompletedTask;
    }
}
