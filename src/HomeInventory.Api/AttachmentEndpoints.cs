using HomeInventory.Application.Attachments;
using HomeInventory.Domain.Attachments;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace HomeInventory.Api;

public static class AttachmentEndpoints
{
    public static RouteGroupBuilder MapAttachmentEndpoints(this RouteGroupBuilder api)
    {
        var attachments = api.MapGroup("/attachments")
            .RequireAuthorization()
            .AddEndpointFilter<HouseholdAccessFilter>();

        attachments.MapPost("", UploadAsync)
            .WithName("UploadAttachment")
            .WithTags("Fotos")
            .DisableAntiforgery()
            .Produces<AttachmentResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        attachments.MapGet("/{id:guid}", GetAsync)
            .WithName("GetAttachment")
            .WithTags("Fotos")
            .Produces(StatusCodes.Status200OK, contentType: "image/jpeg")
            .ProducesProblem(StatusCodes.Status404NotFound);

        attachments.MapGet("/{id:guid}/thumbnail", GetThumbnailAsync)
            .WithName("GetAttachmentThumbnail")
            .WithTags("Fotos")
            .Produces(StatusCodes.Status200OK, contentType: "image/jpeg")
            .ProducesProblem(StatusCodes.Status404NotFound);

        return attachments;
    }

    private static async Task<IResult> UploadAsync(
        HttpRequest request,
        AttachPhotoHandler handler,
        CancellationToken cancellation_token)
    {
        if (!request.HasFormContentType)
        {
            return ApiProblemDetails.FromError(ApiErrors.InvalidBody);
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(cancellation_token);
        }
        catch (InvalidDataException)
        {
            return ApiProblemDetails.FromError(ApiErrors.InvalidBody);
        }

        var file = form.Files.GetFile("file");
        if (file is null)
        {
            return ApiProblemDetails.FromError(ApiErrors.MissingFile);
        }

        var owner_type_text = form["ownerType"].ToString();
        if (!Enum.TryParse<AttachmentOwnerType>(owner_type_text, ignoreCase: true, out var owner_type) ||
            !Enum.IsDefined(owner_type))
        {
            return ApiProblemDetails.FromError(ApiErrors.InvalidOwnerType);
        }

        if (!Guid.TryParse(form["ownerId"].ToString(), out var owner_id) || owner_id == Guid.Empty)
        {
            return ApiProblemDetails.FromError(ApiErrors.InvalidOwnerId);
        }

        var is_primary = false;
        var is_primary_text = form["isPrimary"].ToString();
        if (!string.IsNullOrWhiteSpace(is_primary_text) &&
            !bool.TryParse(is_primary_text, out is_primary))
        {
            return ApiProblemDetails.FromError(ApiErrors.InvalidBody);
        }

        try
        {
            await using var image_stream = file.OpenReadStream();
            var result = await handler.HandleAsync(
                new AttachPhotoCommand(
                    owner_id,
                    owner_type,
                    image_stream,
                    file.FileName,
                    file.ContentType,
                    is_primary),
                cancellation_token);

            if (!result.IsSuccess)
            {
                return ApiProblemDetails.FromError(result.Error!);
            }

            var attachment = result.Value!;
            return TypedResults.Created(
                $"/api/v1/attachments/{attachment.Id}",
                ToResponse(attachment));
        }
        catch (ArgumentException)
        {
            return ApiProblemDetails.FromError(AttachmentErrors.InvalidContentType);
        }
    }

    private static AttachmentResponse ToResponse(AttachmentDto attachment) =>
        new(
            attachment.Id,
            attachment.OwnerType,
            attachment.OwnerId,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.IsPrimary,
            attachment.CreatedAtUtc);

    private static async Task<IResult> GetAsync(
        Guid id,
        GetPhotoContentHandler handler,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new GetPhotoContentQuery(id),
            cancellation_token);
        if (!result.IsSuccess)
        {
            return ApiProblemDetails.FromError(result.Error!);
        }

        var photo = result.Value!;
        return Results.File(photo.Bytes, photo.ContentType);
    }

    private static async Task<IResult> GetThumbnailAsync(
        Guid id,
        GetPhotoContentHandler handler,
        CancellationToken cancellation_token)
    {
        var result = await handler.HandleAsync(
            new GetPhotoContentQuery(id, Thumbnail: true),
            cancellation_token);
        if (!result.IsSuccess)
        {
            return ApiProblemDetails.FromError(result.Error!);
        }

        var photo = result.Value!;
        return Results.File(photo.Bytes, photo.ContentType);
    }
}
