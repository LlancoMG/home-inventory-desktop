using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;
using SkiaSharp;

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
    private const int crop_jpeg_quality = 90;
    private const double crop_margin_ratio = 0.06;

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

    public Result<AssistantPhotoContent> Crop(
        AssistantPhotoContent sanitized_photo,
        AssistantBoundingBox box)
    {
        ArgumentNullException.ThrowIfNull(sanitized_photo);
        ArgumentNullException.ThrowIfNull(box);

        if (sanitized_photo.JpegBytes is null || sanitized_photo.JpegBytes.Length == 0)
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoEmpty);
        }

        using var codec = SKCodec.Create(new SKMemoryStream(sanitized_photo.JpegBytes));
        if (codec is null)
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoUnsupported);
        }

        using var bitmap = SKBitmap.Decode(codec);
        if (bitmap is null || bitmap.Width == 0 || bitmap.Height == 0)
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoUnsupported);
        }

        var crop_area = ToPixels(box, bitmap.Width, bitmap.Height);
        using var cropped = new SKBitmap(crop_area.Width, crop_area.Height);
        if (!bitmap.ExtractSubset(cropped, crop_area))
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoUnsupported);
        }

        using var image = SKImage.FromBitmap(cropped);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, crop_jpeg_quality);
        if (data is null || data.Size == 0)
        {
            return Result<AssistantPhotoContent>.Failure(AssistantModelErrors.PhotoUnsupported);
        }

        return Result<AssistantPhotoContent>.Success(
            new AssistantPhotoContent(data.ToArray(), jpeg_mime_type));
    }

    /// <summary>
    /// Convierte el recuadro (escala 0–1000) a píxeles y le suma un margen
    /// proporcional para no cortar los bordes del artículo.
    /// </summary>
    internal static SKRectI ToPixels(AssistantBoundingBox box, int width, int height)
    {
        var margin_x = (box.Right - box.Left) * crop_margin_ratio;
        var margin_y = (box.Bottom - box.Top) * crop_margin_ratio;
        var left = Scale(box.Left - margin_x, width);
        var top = Scale(box.Top - margin_y, height);
        var right = Math.Max(left + 1, Scale(box.Right + margin_x, width));
        var bottom = Math.Max(top + 1, Scale(box.Bottom + margin_y, height));
        return new SKRectI(left, top, Math.Min(right, width), Math.Min(bottom, height));
    }

    private static int Scale(double value, int size) =>
        (int)Math.Round(
            Math.Clamp(value, 0d, AssistantBoundingBox.scale) / AssistantBoundingBox.scale * size);
}
