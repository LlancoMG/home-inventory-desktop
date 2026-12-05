using HomeInventory.Domain.Common;
using HomeInventory.Domain.Common.ValueObjects;

namespace HomeInventory.Domain.Spaces;

public sealed class Space : Entity
{
    private Space() : base()
    {
        Name = string.Empty;
        Color = string.Empty;
    }

    private Space(Guid household_id, SpaceType type, string name, Guid? parent_id) : base(household_id)
    {
        Type = type;
        Name = name;
        ParentId = parent_id;
        Width = 100;
        Height = 100;
        Depth = 100;
        Color = "#4F8CFF";
    }

    public Guid? ParentId { get; private set; }

    public SpaceType Type { get; private set; }

    public string Name { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public decimal PositionX { get; private set; }

    public decimal PositionY { get; private set; }

    public decimal PositionZ { get; private set; }

    public decimal Width { get; private set; }

    public decimal Height { get; private set; }

    public decimal Depth { get; private set; }

    public decimal RotationYDegrees { get; private set; }

    public string Color { get; private set; }

    /// <summary>Figura con la que se dibuja el espacio en el plano 2D.</summary>
    public SpaceShapeKind ShapeKind { get; private set; } = SpaceShapeKind.Rectangle;

    /// <summary>Contorno normalizado del polígono (vacío para rectángulos y óvalos).</summary>
    public string ShapePoints { get; private set; } = string.Empty;

    public bool WallPerimeterInitialized { get; private set; }

    public int SortOrder { get; private set; }

    public Position3D Position => new(PositionX, PositionY, PositionZ);

    public Dimensions Dimensions => new(Width, Height, Depth);

    public static DomainResult<Space> Create(
        Guid household_id,
        SpaceType type,
        string name,
        SpaceType? parent_type,
        Guid? parent_id,
        string? description = null,
        int sort_order = 0)
    {
        if (household_id == Guid.Empty)
        {
            return DomainResult<Space>.Failure("Space.HouseholdRequired", "El hogar es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return DomainResult<Space>.Failure("Space.NameRequired", "El nombre del espacio es obligatorio.");
        }

        if (!CanContain(parent_type, type) || (type == SpaceType.Home && parent_id is not null))
        {
            return DomainResult<Space>.Failure("Space.InvalidParent", "La jerarquía del espacio no es válida.");
        }

        var space = new Space(household_id, type, name.Trim(), parent_id)
        {
            Description = description?.Trim() ?? string.Empty,
            SortOrder = sort_order
        };

        return DomainResult<Space>.Success(space);
    }

    public DomainResult<Space> UpdateDetails(
        string name,
        string? description,
        int sort_order,
        DateTimeOffset occurred_at_utc)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return DomainResult<Space>.Failure("Space.NameRequired", "El nombre del espacio es obligatorio.");
        }

        Name = name.Trim();
        Description = description?.Trim() ?? string.Empty;
        SortOrder = sort_order;
        MarkUpdated(occurred_at_utc);
        return DomainResult<Space>.Success(this);
    }

    public static bool CanContain(SpaceType? parent_type, SpaceType child_type) =>
        child_type switch
        {
            SpaceType.Home => parent_type is null,
            SpaceType.Room => parent_type == SpaceType.Home,
            SpaceType.Furniture => parent_type == SpaceType.Room,
            SpaceType.Shelf => parent_type == SpaceType.Furniture,
            SpaceType.Box => parent_type is SpaceType.Room or SpaceType.Furniture or SpaceType.Shelf,
            _ => false
        };

    public DomainResult<Space> MoveTo(Guid? new_parent_id, SpaceType? new_parent_type, DateTimeOffset occurred_at_utc)
    {
        return MoveTo(new_parent_id, new_parent_type, new HashSet<Guid>(), occurred_at_utc);
    }

    public DomainResult<Space> MoveTo(
        Guid? new_parent_id,
        SpaceType? new_parent_type,
        IReadOnlySet<Guid> descendant_ids,
        DateTimeOffset occurred_at_utc)
    {
        if (new_parent_id == Id)
        {
            return DomainResult<Space>.Failure("Space.CannotContainItself", "Un espacio no puede contenerse a sí mismo.");
        }

        if (new_parent_id is Guid parent_id && descendant_ids.Contains(parent_id))
        {
            return DomainResult<Space>.Failure("Space.CannotContainDescendant", "Un espacio no puede moverse dentro de uno de sus descendientes.");
        }

        if (!CanContain(new_parent_type, Type))
        {
            return DomainResult<Space>.Failure("Space.InvalidParent", "El nuevo padre no permite este tipo de espacio.");
        }

        ParentId = new_parent_id;
        MarkUpdated(occurred_at_utc);
        return DomainResult<Space>.Success(this);
    }

    public DomainResult<Space> UpdateLayout(
        Position3D position,
        Dimensions dimensions,
        decimal rotation_y_degrees,
        string color,
        DateTimeOffset occurred_at_utc)
    {
        if (rotation_y_degrees < 0 || rotation_y_degrees >= 360)
        {
            return DomainResult<Space>.Failure("Space.InvalidRotation", "La rotación debe estar entre 0 y 359,99 grados.");
        }

        if (string.IsNullOrWhiteSpace(color))
        {
            return DomainResult<Space>.Failure("Space.ColorRequired", "El color del espacio es obligatorio.");
        }

        PositionX = position.X;
        PositionY = position.Y;
        PositionZ = position.Z;
        Width = dimensions.Width;
        Height = dimensions.Height;
        Depth = dimensions.Depth;
        RotationYDegrees = rotation_y_degrees;
        Color = color.Trim();
        MarkUpdated(occurred_at_utc);
        return DomainResult<Space>.Success(this);
    }

    /// <summary>
    /// Cambia la figura con la que se dibuja el espacio. Los polígonos se
    /// validan y se guardan normalizados.
    /// </summary>
    public DomainResult<Space> UpdateShape(
        SpaceShapeKind shape_kind,
        string? shape_points,
        DateTimeOffset occurred_at_utc)
    {
        if (!SpaceShape.TryNormalize(shape_kind, shape_points, out var normalized, out var error))
        {
            return DomainResult<Space>.Failure("Space.InvalidShape", error!);
        }

        ShapeKind = shape_kind;
        ShapePoints = normalized;
        MarkUpdated(occurred_at_utc);
        return DomainResult<Space>.Success(this);
    }

    public void MarkWallPerimeterInitialized() => WallPerimeterInitialized = true;
}
