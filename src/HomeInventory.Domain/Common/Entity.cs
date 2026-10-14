namespace HomeInventory.Domain.Common;

public abstract class Entity
{
    protected Entity(Guid household_id)
    {
        Id = Guid.CreateVersion7();
        HouseholdId = household_id;
        CreatedAtUtc = DateTimeOffset.UtcNow;
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid Id { get; }

    public Guid HouseholdId { get; }

    public DateTimeOffset CreatedAtUtc { get; }

    public DateTimeOffset UpdatedAtUtc { get; protected set; }

    public Guid? CreatedByUserId { get; protected set; }

    public Guid? UpdatedByUserId { get; protected set; }

    public long Version { get; protected set; } = 1;

    public DateTimeOffset? DeletedAtUtc { get; protected set; }

    protected void MarkUpdated(DateTimeOffset occurred_at_utc)
    {
        UpdatedAtUtc = occurred_at_utc;
        Version++;
    }
}
