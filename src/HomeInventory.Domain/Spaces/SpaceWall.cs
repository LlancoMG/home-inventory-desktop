using HomeInventory.Domain.Common;

namespace HomeInventory.Domain.Spaces;

/// <summary>
/// Pared de un espacio, guardada en coordenadas locales del mismo (centímetros
/// sobre el plano X/Z). Las puertas se apoyan en la pared mediante un
/// desplazamiento desde su inicio.
/// </summary>
public sealed class SpaceWall : Entity
{
    private SpaceWall() : base()
    {
    }

    private SpaceWall(
        Guid household_id,
        Guid space_id,
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z,
        decimal thickness,
        decimal height,
        int sort_order) : base(household_id)
    {
        SpaceId = space_id;
        StartX = start_x;
        StartZ = start_z;
        EndX = end_x;
        EndZ = end_z;
        Thickness = thickness;
        Height = height;
        SortOrder = sort_order;
    }

    public Guid SpaceId { get; private set; }

    public decimal StartX { get; private set; }

    public decimal StartZ { get; private set; }

    public decimal EndX { get; private set; }

    public decimal EndZ { get; private set; }

    public decimal Thickness { get; private set; }

    public decimal Height { get; private set; }

    public int SortOrder { get; private set; }

    public decimal LengthCentimeters =>
        SpaceOpeningRules.CalculateLength(StartX, StartZ, EndX, EndZ);

    public static DomainResult<SpaceWall> Create(
        Guid household_id,
        Guid space_id,
        decimal start_x,
        decimal start_z,
        decimal end_x,
        decimal end_z,
        decimal thickness,
        decimal height,
        int sort_order = 0)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<SpaceWall>.Failure(
                "SpaceWall.HouseholdRequired",
                "El hogar de la pared es obligatorio.");
        }

        if (space_id == Guid.Empty)
        {
            return DomainResult<SpaceWall>.Failure(
                "SpaceWall.SpaceRequired",
                "La pared debe pertenecer a un espacio.");
        }

        if (!SpaceOpeningRules.TryValidateWall(
            start_x,
            start_z,
            end_x,
            end_z,
            thickness,
            height,
            out var error_code,
            out var error_message))
        {
            return DomainResult<SpaceWall>.Failure(error_code, error_message);
        }

        return DomainResult<SpaceWall>.Success(new SpaceWall(
            household_id,
            space_id,
            start_x,
            start_z,
            end_x,
            end_z,
            thickness,
            height,
            sort_order));
    }
}
