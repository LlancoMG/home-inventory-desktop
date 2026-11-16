using HomeInventory.Application.Common;
using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Spaces;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Application.Spaces;

public sealed record UpdateSpaceCommand(
    Guid SpaceId,
    string Name,
    string? Description = null,
    decimal? PositionX = null,
    decimal? PositionY = null,
    decimal? PositionZ = null,
    decimal? Width = null,
    decimal? Height = null,
    decimal? Depth = null,
    decimal? RotationYDegrees = null,
    string? Color = null,
    int? SortOrder = null,
    long? ExpectedVersion = null,
    SpaceShapeKind? ShapeKind = null,
    string? ShapePoints = null);

public sealed class UpdateSpaceHandler
{
    private readonly IAppDbContext _db_context;
    private readonly IClock _clock;

    public UpdateSpaceHandler(IAppDbContext db_context, IClock clock)
    {
        _db_context = db_context;
        _clock = clock;
    }

    public async Task<Result<long>> HandleAsync(UpdateSpaceCommand command, CancellationToken cancellation_token = default)
    {
        var space = await _db_context.Spaces
            .FirstOrDefaultAsync(s => s.Id == command.SpaceId, cancellation_token);

        if (space is null)
        {
            return Result<long>.Failure(SpaceErrors.NotFound);
        }

        if (command.ExpectedVersion is long expected_version &&
            expected_version != space.Version)
        {
            return Result<long>.Failure(ConcurrencyErrors.VersionMismatch);
        }

        var details_result = space.UpdateDetails(
            command.Name,
            command.Description ?? space.Description,
            command.SortOrder ?? space.SortOrder,
            _clock.UtcNow);

        if (!details_result.IsSuccess)
        {
            return Result<long>.Failure(new Error(details_result.Error!.Code, details_result.Error.Message, ErrorType.Validation));
        }

        var position = new Position3D(
            command.PositionX ?? space.PositionX,
            command.PositionY ?? space.PositionY,
            command.PositionZ ?? space.PositionZ);

        var dimensions_result = Dimensions.Create(
            command.Width ?? space.Width,
            command.Height ?? space.Height,
            command.Depth ?? space.Depth);

        if (!dimensions_result.IsSuccess)
        {
            return Result<long>.Failure(new Error(dimensions_result.Error!.Code, dimensions_result.Error.Message, ErrorType.Validation));
        }

        var layout_result = space.UpdateLayout(
            position,
            dimensions_result.Value!,
            command.RotationYDegrees ?? space.RotationYDegrees,
            command.Color ?? space.Color,
            _clock.UtcNow);

        if (!layout_result.IsSuccess)
        {
            return Result<long>.Failure(new Error(layout_result.Error!.Code, layout_result.Error.Message, ErrorType.Validation));
        }

        if (command.ShapeKind is SpaceShapeKind shape_kind)
        {
            var shape_result = space.UpdateShape(shape_kind, command.ShapePoints, _clock.UtcNow);
            if (!shape_result.IsSuccess)
            {
                return Result<long>.Failure(new Error(shape_result.Error!.Code, shape_result.Error.Message, ErrorType.Validation));
            }
        }

        await _db_context.SaveChangesAsync(cancellation_token);
        return Result<long>.Success(space.Version);
    }
}
