namespace HomeInventory.Domain.Audit;

/// <summary>
/// Registro inmutable de un cambio guardado: quién lo hizo, sobre qué
/// entidad, qué acción y qué campos cambiaron. No hereda de Entity porque
/// nunca se edita ni se borra, y así no se audita a sí mismo.
/// </summary>
public sealed class AuditEntry
{
    public const int max_entity_type_length = 64;
    public const int max_entity_name_length = 300;

    private AuditEntry()
    {
        EntityType = string.Empty;
        EntityName = string.Empty;
        Changes = string.Empty;
    }

    private AuditEntry(
        Guid household_id,
        DateTimeOffset occurred_at_utc,
        Guid? user_id,
        string entity_type,
        Guid entity_id,
        string entity_name,
        AuditAction action,
        string changes)
    {
        Id = Guid.CreateVersion7();
        HouseholdId = household_id;
        OccurredAtUtc = occurred_at_utc;
        UserId = user_id;
        EntityType = entity_type;
        EntityId = entity_id;
        EntityName = entity_name;
        Action = action;
        Changes = changes;
    }

    public Guid Id { get; private set; }

    public Guid HouseholdId { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public Guid? UserId { get; private set; }

    public string EntityType { get; private set; }

    public Guid EntityId { get; private set; }

    /// <summary>Nombre de la entidad en ese momento, para leer el registro aunque luego se renombre o borre.</summary>
    public string EntityName { get; private set; }

    public AuditAction Action { get; private set; }

    /// <summary>JSON con la lista de campos cambiados (campo, valor anterior, valor nuevo).</summary>
    public string Changes { get; private set; }

    public static AuditEntry Create(
        Guid household_id,
        DateTimeOffset occurred_at_utc,
        Guid? user_id,
        string entity_type,
        Guid entity_id,
        string? entity_name,
        AuditAction action,
        string changes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entity_type);
        ArgumentNullException.ThrowIfNull(changes);
        if (!Enum.IsDefined(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action));
        }

        return new AuditEntry(
            household_id,
            occurred_at_utc,
            user_id,
            Truncate(entity_type.Trim(), max_entity_type_length),
            entity_id,
            Truncate((entity_name ?? string.Empty).Trim(), max_entity_name_length),
            action,
            changes);
    }

    private static string Truncate(string value, int max_length) =>
        value.Length <= max_length ? value : value[..max_length];
}

public enum AuditAction
{
    Created,
    Updated,
    Deleted
}
