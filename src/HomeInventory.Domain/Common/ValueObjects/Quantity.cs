using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Common.ValueObjects;

public sealed record Quantity(decimal Value, UnitOfMeasure Unit)
{
    public static DomainResult<Quantity> Create(decimal value, UnitOfMeasure unit)
    {
        if (value < 0)
        {
            return DomainResult<Quantity>.Failure("Quantity.MustNotBeNegative", "La cantidad no puede ser negativa.");
        }

        return DomainResult<Quantity>.Success(new Quantity(value, unit));
    }
}
