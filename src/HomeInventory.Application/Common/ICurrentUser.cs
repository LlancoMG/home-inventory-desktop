namespace HomeInventory.Application.Common;

public interface ICurrentUser
{
    Guid UserId { get; }

    Guid HouseholdId { get; }
}

public sealed record CurrentUser(Guid UserId, Guid HouseholdId) : ICurrentUser;
