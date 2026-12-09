using SkiaSharp;

namespace HomeInventory.Infrastructure.Storage;

public sealed record ProcessedPhotoResult(
    byte[] FullBytes,
    byte[] ThumbnailBytes,
    int FullWidth,
    int FullHeight,
    int ThumbnailWidth,
    int ThumbnailHeight,
    string ContentType);

public static class PhotoProcessor
{
    public const int MaxFullDimension = 1600;
    public const int MaxThumbnailDimension = 256;

    public static ProcessedPhotoResult Process(Stream imageStream)
    {
        using var originalBitmap = DecodeBitmap(imageStream);

        var (fullWidth, fullHeight, fullBytes) = ResizeAndEncodeJpeg(
            originalBitmap,
            MaxFullDimension,
            quality: 85,
            SKFilterQuality.High);

        var (thumbWidth, thumbHeight, thumbBytes) = ResizeAndEncodeJpeg(
            originalBitmap,
            MaxThumbnailDimension,
            quality: 80,
            SKFilterQuality.Medium);

        return new ProcessedPhotoResult(
            fullBytes,
            thumbBytes,
            fullWidth,
            fullHeight,
            thumbWidth,
            thumbHeight,
            "image/jpeg");
    }

    /// <summary>
    /// Reencuadra la imagen hasta <see cref="MaxFullDimension"/> px y la
    /// recodifica como JPEG de calidad 85 sin conservar metadatos EXIF.
    /// </summary>
    public static byte[] ProcessFullJpeg(Stream image_stream)
    {
        using var original_bitmap = DecodeBitmap(image_stream);
        var (_, _, full_bytes) = ResizeAndEncodeJpeg(
            original_bitmap,
            MaxFullDimension,
            quality: 85,
            SKFilterQuality.High);
        return full_bytes;
    }

    private static SKBitmap DecodeBitmap(Stream image_stream)
    {
        ArgumentNullException.ThrowIfNull(image_stream);

        if (image_stream.CanSeek)
        {
            image_stream.Position = 0;
        }

        using var sk_data = SKData.Create(image_stream);
        if (sk_data is null || sk_data.IsEmpty)
        {
            throw new ArgumentException("El contenido de la imagen está vacío o corrupto.", nameof(image_stream));
        }

        using var codec = SKCodec.Create(sk_data);
        if (codec is null)
        {
            throw new ArgumentException("El formato de la imagen no es válido o soportado.", nameof(image_stream));
        }

        var original_bitmap = SKBitmap.Decode(codec);
        if (original_bitmap is null)
        {
            throw new ArgumentException("No se pudo decodificar la imagen provista.", nameof(image_stream));
        }

        return original_bitmap;
    }

    private static (int Width, int Height, byte[] Bytes) ResizeAndEncodeJpeg(
        SKBitmap original_bitmap,
        int max_dimension,
        int quality,
        SKFilterQuality filter_quality)
    {
        var (width, height) = CalculateDimensions(original_bitmap.Width, original_bitmap.Height, max_dimension);
        if (width == original_bitmap.Width && height == original_bitmap.Height)
        {
            using var image = SKImage.FromBitmap(original_bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
            return (width, height, data.ToArray());
        }

        var info = new SKImageInfo(width, height, original_bitmap.ColorType, original_bitmap.AlphaType);
        using var resized_bitmap = original_bitmap.Resize(info, filter_quality);
        if (resized_bitmap is null)
        {
            throw new InvalidOperationException("Falló el redimensionado de la imagen.");
        }

        using var resized_image = SKImage.FromBitmap(resized_bitmap);
        using var encoded_data = resized_image.Encode(SKEncodedImageFormat.Jpeg, quality);
        return (width, height, encoded_data.ToArray());
    }

    private static (int Width, int Height) CalculateDimensions(int originalWidth, int originalHeight, int maxDimension)
    {
        if (originalWidth <= maxDimension && originalHeight <= maxDimension)
        {
            return (originalWidth, originalHeight);
        }

        float ratio = (float)originalWidth / originalHeight;
        if (originalWidth >= originalHeight)
        {
            var width = maxDimension;
            var height = Math.Max(1, (int)Math.Round(maxDimension / ratio));
            return (width, height);
        }
        else
        {
            var height = maxDimension;
            var width = Math.Max(1, (int)Math.Round(maxDimension * ratio));
            return (width, height);
        }
    }
}
