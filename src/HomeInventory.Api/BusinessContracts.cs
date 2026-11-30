using HomeInventory.Application.Common;
using HomeInventory.Domain.Attachments;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Api;

public sealed record CreatedResponse(Guid Id);

public sealed record AttachmentResponse(
    Guid Id,
    AttachmentOwnerType OwnerType,
    Guid OwnerId,
    string ContentType,
    long SizeBytes,
    bool IsPrimary,
    DateTimeOffset CreatedAtUtc);

public sealed record CreateSpaceRequest(
    SpaceType Type,
    string? Name,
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

public sealed record UpdateSpaceRequest(
    string? Name,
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
    SpaceShapeKind? ShapeKind = null,
    string? ShapePoints = null);

public sealed record MoveSpaceRequest(Guid? NewParentId);

public sealed record CreateCategoryRequest(
    string? Name,
    string Icon = "box",
    string Color = "#4F8CFF",
    int? ExpiryAlertDays = 14);

public sealed record CreateItemRequest(
    Guid CategoryId,
    string? Name,
    string? Description,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    Guid FirstSpaceId,
    decimal FirstQuantity,
    DateOnly? ExpiryDate = null,
    string? Barcode = null,
    string? Brand = null,
    IReadOnlyDictionary<string, string>? ExtraData = null);

public sealed record UpdateItemRequest(
    string? Name,
    string? Description,
    UnitOfMeasure Unit,
    decimal MinimumStock,
    string? Barcode = null,
    string? Brand = null,
    int? ExpiryAlertDaysOverride = null,
    decimal? PurchasePrice = null,
    DateOnly? PurchaseDate = null,
    DateOnly? WarrantyUntil = null,
    string? SerialNumber = null,
    IReadOnlyList<string>? Tags = null,
    string? Notes = null,
    IReadOnlyDictionary<string, string>? ExtraData = null);

public sealed record AddStockRequest(
    Guid SpaceId,
    decimal Quantity,
    DateOnly? ExpiryDate = null,
    string? Notes = null);

public sealed record TransferLotRequest(Guid DestinationSpaceId, decimal Quantity);

public sealed record AdjustStockRequest(decimal NewQuantity, string? Reason = null);

public sealed record RemoveStockRequest(decimal Quantity, string? Reason = null);

public sealed record MoveItemRequest(Guid DestinationSpaceId);

public sealed record CreateLoanRequest(
    Guid LotId,
    Guid ContactId,
    decimal Quantity,
    DateOnly ExpectedReturnDate,
    string? Notes = null);

public sealed record ReturnLoanRequest(Guid DestinationSpaceId);

internal static class ApiErrors
{
    public static readonly Error InvalidBody = new(
        "Api.InvalidBody",
        "El cuerpo de la solicitud es obligatorio.",
        ErrorType.Validation);

    public static readonly Error InvalidLimit = new(
        "Api.InvalidLimit",
        "El límite debe estar entre 1 y 200.",
        ErrorType.Validation);

    public static readonly Error InvalidStatus = new(
        "Api.InvalidStatus",
        "El estado debe ser all, lowStock, outOfStock o expiringSoon.",
        ErrorType.Validation);

    public static readonly Error InvalidLoanStatus = new(
        "Api.InvalidLoanStatus",
        "El estado debe ser open, returned u overdue.",
        ErrorType.Validation);

    public static readonly Error MissingFile = new(
        "Api.MissingFile",
        "La solicitud debe incluir un archivo en el campo 'file'.",
        ErrorType.Validation);

    public static readonly Error InvalidOwnerType = new(
        "Api.InvalidOwnerType",
        "El tipo de propietario debe ser item o space.",
        ErrorType.Validation);

    public static readonly Error InvalidOwnerId = new(
        "Api.InvalidOwnerId",
        "El identificador del propietario es obligatorio.",
        ErrorType.Validation);

    public static readonly Error InvalidIfMatch = new(
        "Api.InvalidIfMatch",
        "La cabecera If-Match debe contener un ETag numérico entre comillas.",
        ErrorType.Validation);
}
