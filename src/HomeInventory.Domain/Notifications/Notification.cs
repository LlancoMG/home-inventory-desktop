using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Notifications;

/// <summary>Tipos de aviso interno de la app (documento 09).</summary>
public enum NotificationType
{
    ExpiryApproaching,
    Expired,
    LowStock,
    OutOfStock,
    WarrantyExpiring,
    LoanOverdue,
    LoanDueSoon,
    ChangedByOther
}

public enum NotificationSeverity
{
    Info,
    Warning,
    Critical
}

/// <summary>
/// Aviso interno dirigido a un usuario o a todo el hogar. El ciclo de vida es
/// nueva → leída → pospuesta → descartada o resuelta; el evaluador de alertas
/// crea las nuevas y las resuelve cuando la condición deja de cumplirse.
/// </summary>
public sealed class Notification : Entity
{
    private Notification() : base()
    {
        Title = string.Empty;
        Message = string.Empty;
        EntityType = string.Empty;
        DedupeKey = string.Empty;
    }

    private Notification(
        Guid household_id,
        Guid? user_id,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string entity_type,
        Guid? entity_id,
        string dedupe_key) : base(household_id)
    {
        UserId = user_id;
        Type = type;
        Severity = severity;
        Title = title.Trim();
        Message = message.Trim();
        EntityType = entity_type.Trim();
        EntityId = entity_id;
        DedupeKey = dedupe_key.Trim();
    }

    public Guid? UserId { get; private set; }

    public NotificationType Type { get; private set; }

    public NotificationSeverity Severity { get; private set; }

    public string Title { get; private set; }

    public string Message { get; private set; }

    public string EntityType { get; private set; }

    public Guid? EntityId { get; private set; }

    public string DedupeKey { get; private set; }

    public DateTimeOffset? ReadAtUtc { get; private set; }

    public DateTimeOffset? SnoozedUntilUtc { get; private set; }

    public DateTimeOffset? DismissedAtUtc { get; private set; }

    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    public bool IsRead => ReadAtUtc is not null;

    public bool IsDismissed => DismissedAtUtc is not null;

    public bool IsResolved => ResolvedAtUtc is not null;

    /// <summary>Severidad que corresponde a cada tipo según el documento 09.</summary>
    public static NotificationSeverity DefaultSeverityFor(NotificationType type) =>
        type switch
        {
            NotificationType.Expired or NotificationType.OutOfStock => NotificationSeverity.Critical,
            NotificationType.WarrantyExpiring or NotificationType.LoanDueSoon or
                NotificationType.ChangedByOther => NotificationSeverity.Info,
            _ => NotificationSeverity.Warning
        };

    public static DomainResult<Notification> Create(
        Guid household_id,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string entity_type,
        Guid? entity_id,
        string dedupe_key,
        Guid? user_id = null)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<Notification>.Failure(
                "Notification.HouseholdRequired",
                "El hogar de la notificación es obligatorio.");
        }

        if (!Enum.IsDefined(type))
        {
            return DomainResult<Notification>.Failure(
                "Notification.InvalidType",
                "El tipo de notificación no es válido.");
        }

        if (!Enum.IsDefined(severity))
        {
            return DomainResult<Notification>.Failure(
                "Notification.InvalidSeverity",
                "La severidad de la notificación no es válida.");
        }

        if (user_id == Guid.Empty)
        {
            return DomainResult<Notification>.Failure(
                "Notification.InvalidUser",
                "El usuario de la notificación no es válido.");
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return DomainResult<Notification>.Failure(
                "Notification.TitleRequired",
                "El título de la notificación es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            return DomainResult<Notification>.Failure(
                "Notification.MessageRequired",
                "El mensaje de la notificación es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(entity_type))
        {
            return DomainResult<Notification>.Failure(
                "Notification.EntityTypeRequired",
                "El tipo de entidad de la notificación es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(dedupe_key))
        {
            return DomainResult<Notification>.Failure(
                "Notification.DedupeKeyRequired",
                "La clave de deduplicación es obligatoria.");
        }

        return DomainResult<Notification>.Success(new Notification(
            household_id,
            user_id,
            type,
            severity,
            title,
            message,
            entity_type,
            entity_id,
            dedupe_key));
    }

    /// <summary>Marca el aviso como leído. Es idempotente.</summary>
    public DomainResult<Notification> MarkAsRead(DateTimeOffset read_at_utc)
    {
        if (!IsActive)
        {
            return DomainResult<Notification>.Failure(
                "Notification.NotActive",
                "La notificación ya no está activa.");
        }

        if (ReadAtUtc is not null)
        {
            return DomainResult<Notification>.Success(this);
        }

        ReadAtUtc = read_at_utc;
        MarkUpdated(read_at_utc);
        return DomainResult<Notification>.Success(this);
    }

    /// <summary>Oculta el aviso hasta la fecha indicada, que debe ser futura.</summary>
    public DomainResult<Notification> Snooze(
        DateTimeOffset snoozed_until_utc,
        DateTimeOffset occurred_at_utc)
    {
        if (!IsActive)
        {
            return DomainResult<Notification>.Failure(
                "Notification.NotActive",
                "La notificación ya no está activa.");
        }

        if (snoozed_until_utc <= occurred_at_utc)
        {
            return DomainResult<Notification>.Failure(
                "Notification.InvalidSnooze",
                "La fecha de posposición debe ser posterior a la actual.");
        }

        SnoozedUntilUtc = snoozed_until_utc;
        MarkUpdated(occurred_at_utc);
        return DomainResult<Notification>.Success(this);
    }

    /// <summary>Descarta el aviso para el usuario. Es idempotente.</summary>
    public DomainResult<Notification> Dismiss(DateTimeOffset dismissed_at_utc)
    {
        if (IsDismissed)
        {
            return DomainResult<Notification>.Success(this);
        }

        DismissedAtUtc = dismissed_at_utc;
        SnoozedUntilUtc = null;
        MarkUpdated(dismissed_at_utc);
        return DomainResult<Notification>.Success(this);
    }

    /// <summary>
    /// Marca el aviso como resuelto cuando la condición que lo originó ya no se
    /// cumple. Es idempotente.
    /// </summary>
    public DomainResult<Notification> Resolve(DateTimeOffset resolved_at_utc)
    {
        if (IsResolved)
        {
            return DomainResult<Notification>.Success(this);
        }

        ResolvedAtUtc = resolved_at_utc;
        SnoozedUntilUtc = null;
        MarkUpdated(resolved_at_utc);
        return DomainResult<Notification>.Success(this);
    }

    /// <summary>
    /// Reactiva un aviso resuelto cuando la condición vuelve a cumplirse. Un
    /// aviso descartado por el usuario no se reactiva.
    /// </summary>
    public DomainResult<Notification> Reopen(DateTimeOffset reopened_at_utc)
    {
        if (IsDismissed)
        {
            return DomainResult<Notification>.Failure(
                "Notification.NotActive",
                "La notificación fue descartada por el usuario.");
        }

        if (!IsResolved)
        {
            return DomainResult<Notification>.Success(this);
        }

        ResolvedAtUtc = null;
        ReadAtUtc = null;
        SnoozedUntilUtc = null;
        MarkUpdated(reopened_at_utc);
        return DomainResult<Notification>.Success(this);
    }

    /// <summary>Un aviso activo no está descartado, ni resuelto, ni pospuesto.</summary>
    public bool IsVisibleAt(DateTimeOffset now) =>
        IsActive && (SnoozedUntilUtc is null || SnoozedUntilUtc <= now);

    private bool IsActive => !IsDismissed && !IsResolved;
}
