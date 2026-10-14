using HomeInventory.Domain.Spaces;

namespace HomeInventory.Application.Spaces;

public interface ISpaceStore
{
    IReadOnlyCollection<Space> Spaces { get; }

    Task AddAsync(Space space, CancellationToken cancellation_token);
}
