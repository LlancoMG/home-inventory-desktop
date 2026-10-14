namespace HomeInventory.Domain.Common.ValueObjects;

public sealed record Dimensions(decimal Width, decimal Height, decimal Depth)
{
    public static DomainResult<Dimensions> Create(decimal width, decimal height, decimal depth)
    {
        if (width <= 0 || height <= 0 || depth <= 0)
        {
            return DomainResult<Dimensions>.Failure("Dimensions.MustBePositive", "Las dimensiones deben ser mayores que cero.");
        }

        return DomainResult<Dimensions>.Success(new Dimensions(width, height, depth));
    }
}
