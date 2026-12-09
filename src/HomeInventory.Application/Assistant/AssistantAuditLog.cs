namespace HomeInventory.Application.Assistant;

/// <summary>
/// Entrada de auditoría local. Nunca incluye el texto del mensaje, la foto, el
/// token ni la clave; solo la acción, el resultado y los identificadores
/// necesarios para reconstruir qué pasó.
/// </summary>
public sealed record AssistantAuditEntry(
    DateTimeOffset Timestamp,
    long ChatId,
    long UserId,
    Guid? LinkedUserId,
    string Action,
    string Result,
    long DurationMilliseconds,
    IReadOnlyList<Guid>? ItemIds = null,
    string? Detail = null);

public interface IAssistantAuditLog
{
    Task WriteAsync(
        AssistantAuditEntry entry,
        CancellationToken cancellation_token = default);
}

public sealed class NullAssistantAuditLog : IAssistantAuditLog
{
    public static readonly NullAssistantAuditLog Instance = new();

    public Task WriteAsync(
        AssistantAuditEntry entry,
        CancellationToken cancellation_token = default) =>
        Task.CompletedTask;
}
