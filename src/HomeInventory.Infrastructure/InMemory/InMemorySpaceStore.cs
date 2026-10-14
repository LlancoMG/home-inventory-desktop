using HomeInventory.Application.Spaces;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Infrastructure.InMemory;

public sealed class InMemorySpaceStore : ISpaceStore
{
    private readonly List<Space> _spaces = [];

    public IReadOnlyCollection<Space> Spaces => _spaces;

    public Task AddAsync(Space space, CancellationToken cancellation_token)
    {
        _spaces.Add(space);
        return Task.CompletedTask;
    }

    public static InMemorySpaceStore CreateDemo(Guid household_id)
    {
        var store = new InMemorySpaceStore();
        var home = Space.Create(household_id, SpaceType.Home, "Mi casa", null, null).Value!;
        var kitchen = Space.Create(household_id, SpaceType.Room, "Cocina", SpaceType.Home, home.Id).Value!;
        var pantry = Space.Create(household_id, SpaceType.Furniture, "Despensa", SpaceType.Room, kitchen.Id).Value!;
        var shelf = Space.Create(household_id, SpaceType.Shelf, "Estante 1", SpaceType.Furniture, pantry.Id).Value!;
        store._spaces.AddRange([home, kitchen, pantry, shelf]);
        return store;
    }
}
