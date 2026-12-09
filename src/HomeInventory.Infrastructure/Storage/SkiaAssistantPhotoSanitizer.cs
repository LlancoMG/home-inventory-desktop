using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Infrastructure.Storage;

/// <summary>
/// Implementación con SkiaSharp de <see cref="IAssistantPhotoSanitizer"/>.
/// Limita el tamaño, reencuadra hasta 1600 px y recodifica a JPEG de calidad
/// 85 para descartar metadatos EXIF/GPS antes de enviar la foto a Gemini.
/// </summary>
public sealed class SkiaAssistantPhotoSanitizer : IAssistantPhotoSanitizer
{
    public const int maximum_photo_bytes = 20 * 1024 * 1024;
    private const string jpeg_mime_type = "image/jpeg";
    private const string generic_binary_mime_type = "application/octet-stream";

    public Result<AssistantPhotoContent> Sanitize(AssistantPhotoContent raw_photo)
    {
        ArgumentNullException.ThrowIfNull(raw_photo);

        if (raw_photo.JpegBytes is null || raw_photo.JpegBytes.Length == 0)
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoEmpty);
        }

        if (raw_photo.JpegBytes.Length > maximum_photo_bytes)
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoTooLarge);
        }

        // "application/octet-stream" es un tipo genérico (Telegram lo usa al
        // descargar archivos); en ese caso decide el decodificador de SkiaSharp.
        if (!string.IsNullOrWhiteSpace(raw_photo.MimeType)
            && !raw_photo.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            && !raw_photo.MimeType.Equals(generic_binary_mime_type, StringComparison.OrdinalIgnoreCase))
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoUnsupported);
        }

        try
        {
            using var stream = new MemoryStream(raw_photo.JpegBytes, writable: false);
            var sanitized_bytes = PhotoProcessor.ProcessFullJpeg(stream);
            if (sanitized_bytes.Length == 0)
            {
                return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoUnsupported);
            }

            if (sanitized_bytes.Length > maximum_photo_bytes)
            {
                return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoTooLarge);
            }

            return Result<AssistantPhotoContent>.Success(
                new AssistantPhotoContent(sanitized_bytes, jpeg_mime_type));
        }
        catch (ArgumentException)
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoUnsupported);
        }
        catch (InvalidOperationException)
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoUnsupported);
        }
    }
}
