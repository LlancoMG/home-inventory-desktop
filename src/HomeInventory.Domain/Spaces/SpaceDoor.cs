using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Spaces;

/// <summary>
/// Puerta abierta en una pared. El desplazamiento se mide en centímetros desde
/// el inicio de la pared; el ancho y la altura definen el hueco y el dintel.
/// </summary>
public sealed class SpaceDoor : Entity
{
    private SpaceDoor() : base()
    {
    }

    private SpaceDoor(
        Guid household_id,
        Guid wall_id,
        decimal offset_centimeters,
        decimal width,
        decimal height,
        bool is_opening) : base(household_id)
    {
        WallId = wall_id;
        OffsetCentimeters = offset_centimeters;
        Width = width;
        Height = height;
        IsOpening = is_opening;
    }

    public Guid WallId { get; private set; }

    public decimal OffsetCentimeters { get; private set; }

    public decimal Width { get; private set; }

    public decimal Height { get; private set; }

    public bool IsOpening { get; private set; }

    public static DomainResult<SpaceDoor> Create(
        Guid household_id,
        SpaceWall wall,
        decimal offset_centimeters,
        decimal width,
        decimal height,
        bool is_opening = false)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<SpaceDoor>.Failure(
                "SpaceDoor.HouseholdRequired",
                "El hogar de la puerta es obligatorio.");
        }

        if (!SpaceOpeningRules.TryValidateDoor(
            offset_centimeters,
            width,
            height,
            wall.LengthCentimeters,
            wall.Height,
            out var error_code,
            out var error_message))
        {
            return DomainResult<SpaceDoor>.Failure(error_code, error_message);
        }

        return DomainResult<SpaceDoor>.Success(new SpaceDoor(
            household_id,
            wall.Id,
            offset_centimeters,
            width,
            height,
            is_opening));
    }
}
