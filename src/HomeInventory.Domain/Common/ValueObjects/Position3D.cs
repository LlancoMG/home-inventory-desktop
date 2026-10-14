namespace HomeInventory.Domain.Common.ValueObjects;

public sealed record Position3D(decimal X, decimal Y, decimal Z)
{
    public static Position3D Zero { get; } = new(0, 0, 0);

    public Position3D Add(Position3D other_position) =>
        new(X + other_position.X, Y + other_position.Y, Z + other_position.Z);
}
