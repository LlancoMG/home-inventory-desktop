namespace HomeInventory.Domain.Common;

public abstract class Entity
{
    protected Entity()
    {
    }

    protected Entity(Guid household_id)
        : this(household_id, Guid.CreateVersion7())
    {
    }

    protected Entity(Guid household_id, Guid id)
    {
        Id = id;
        HouseholdId = household_id;
        CreatedAtUtc = DateTimeOffset.UtcNow;
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid HouseholdId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public Guid? UpdatedByUserId { get; private set; }

    public long Version { get; private set; } = 1;

    public DateTimeOffset? DeletedAtUtc { get; private set; }

    protected void MarkUpdated(DateTimeOffset occurred_at_utc)
    {
        UpdatedAtUtc = occurred_at_utc;
        Version++;
    }

    public void Delete(DateTimeOffset deleted_at_utc)
    {
        DeletedAtUtc = deleted_at_utc;
        MarkUpdated(deleted_at_utc);
    }
}
