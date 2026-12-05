using HomeInventory.Application.Common;
using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Spaces;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record CreateSpaceCommand(
    SpaceType Type,
    string Name,
    Guid? ParentId = null,
    string? Description = null,
    decimal? PositionX = null,
    decimal? PositionY = null,
    decimal? PositionZ = null,
    decimal? Width = null,
    decimal? Height = null,
    decimal? Depth = null,
    decimal? RotationYDegrees = null,
    string? Color = null,
    int SortOrder = 0,
    SpaceShapeKind? ShapeKind = null,
    string? ShapePoints = null);

public sealed class CreateSpaceHandler
{
    private readonly IAppDbContext _db_context;
    private readonly ICurrentUser _current_user;
    private readonly IClock _clock;

    public CreateSpaceHandler(IAppDbContext db_context, ICurrentUser current_user, IClock clock)
    {
        _db_context = db_context;
        _current_user = current_user;
        _clock = clock;
    }

    public async Task<Result<Guid>> HandleAsync(CreateSpaceCommand command, CancellationToken cancellation_token = default)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return Result<Guid>.Failure(SpaceErrors.NameRequired);
        }

        SpaceType? parent_type = null;
        if (command.Type == SpaceType.Home)
        {
            if (command.ParentId is not null)
            {
                return Result<Guid>.Failure(SpaceErrors.InvalidParent);
            }
        }
        else
        {
            if (command.ParentId is null)
            {
                return Result<Guid>.Failure(SpaceErrors.InvalidParent);
            }

            var parent = await _db_context.Spaces
                .FirstOrDefaultAsync(s => s.Id == command.ParentId, cancellation_token);

            if (parent is null)
            {
                return Result<Guid>.Failure(SpaceErrors.ParentNotFound);
            }

            if (!Space.CanContain(parent.Type, command.Type))
            {
                return Result<Guid>.Failure(SpaceErrors.InvalidParent);
            }

            parent_type = parent.Type;
        }

        var space_result = Space.Create(
            _current_user.HouseholdId,
            command.Type,
            command.Name,
            parent_type,
            command.ParentId,
            command.Description,
            command.SortOrder);

        if (!space_result.IsSuccess)
        {
            return Result<Guid>.Failure(new Error(space_result.Error!.Code, space_result.Error.Message, ErrorType.Validation));
        }

        var space = space_result.Value!;

        if (command.PositionX.HasValue || command.PositionY.HasValue || command.PositionZ.HasValue ||
            command.Width.HasValue || command.Height.HasValue || command.Depth.HasValue ||
            command.RotationYDegrees.HasValue || !string.IsNullOrWhiteSpace(command.Color))
        {
            var position = new Position3D(command.PositionX ?? 0, command.PositionY ?? 0, command.PositionZ ?? 0);
            var dimensions_result = Dimensions.Create(command.Width ?? 100, command.Height ?? 100, command.Depth ?? 100);
            if (!dimensions_result.IsSuccess)
            {
                return Result<Guid>.Failure(new Error(dimensions_result.Error!.Code, dimensions_result.Error.Message, ErrorType.Validation));
            }

            var layout_result = space.UpdateLayout(
                position,
                dimensions_result.Value!,
                command.RotationYDegrees ?? 0,
                command.Color ?? "#4F8CFF",
                _clock.UtcNow);

            if (!layout_result.IsSuccess)
            {
                return Result<Guid>.Failure(new Error(layout_result.Error!.Code, layout_result.Error.Message, ErrorType.Validation));
            }
        }

        if (command.ShapeKind is SpaceShapeKind shape_kind)
        {
            var shape_result = space.UpdateShape(shape_kind, command.ShapePoints, _clock.UtcNow);
            if (!shape_result.IsSuccess)
            {
                return Result<Guid>.Failure(new Error(shape_result.Error!.Code, shape_result.Error.Message, ErrorType.Validation));
            }
        }

        var perimeter_walls = new List<SpaceWall>();
        var perimeter = SpaceWallPerimeterBuilder.Build(space);
        for (var index = 0; index < perimeter.Count; index++)
        {
            var segment = perimeter[index];
            var wall_result = SpaceWall.Create(
                _db_context.HouseholdId,
                space.Id,
                segment.StartX,
                segment.StartZ,
                segment.EndX,
                segment.EndZ,
                SpaceWallPerimeterBuilder.standard_wall_thickness_centimeters,
                space.Height,
                index);
            if (!wall_result.IsSuccess)
            {
                return Result<Guid>.Failure(
                    new Error(wall_result.Error!.Code, wall_result.Error.Message, ErrorType.Validation));
            }

            perimeter_walls.Add(wall_result.Value!);
        }

        if (space.Type == SpaceType.Room)
        {
            space.MarkWallPerimeterInitialized();
        }

        await _db_context.Spaces.AddAsync(space, cancellation_token);
        await _db_context.SpaceWalls.AddRangeAsync(perimeter_walls, cancellation_token);
        await _db_context.SaveChangesAsync(cancellation_token);

        return Result<Guid>.Success(space.Id);
    }
}
