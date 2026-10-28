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
        ArgumentNullException.ThrowIfNull(imageStream);

        if (imageStream.CanSeek)
        {
            imageStream.Position = 0;
        }

        using var skData = SKData.Create(imageStream);
        if (skData is null || skData.IsEmpty)
        {
            throw new ArgumentException("El contenido de la imagen está vacío o corrupto.", nameof(imageStream));
        }

        using var codec = SKCodec.Create(skData);
        if (codec is null)
        {
            throw new ArgumentException("El formato de la imagen no es válido o soportado.", nameof(imageStream));
        }

        using var originalBitmap = SKBitmap.Decode(codec);
        if (originalBitmap is null)
        {
            throw new ArgumentException("No se pudo decodificar la imagen provista.", nameof(imageStream));
        }

        var (fullWidth, fullHeight) = CalculateDimensions(originalBitmap.Width, originalBitmap.Height, MaxFullDimension);
        byte[] fullBytes;
        if (fullWidth == originalBitmap.Width && fullHeight == originalBitmap.Height)
        {
            using var image = SKImage.FromBitmap(originalBitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
            fullBytes = data.ToArray();
        }
        else
        {
            var info = new SKImageInfo(fullWidth, fullHeight, originalBitmap.ColorType, originalBitmap.AlphaType);
            using var resizedBitmap = originalBitmap.Resize(info, SKFilterQuality.High);
            if (resizedBitmap is null)
            {
                throw new InvalidOperationException("Falló el redimensionado de la imagen.");
            }
            using var image = SKImage.FromBitmap(resizedBitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
            fullBytes = data.ToArray();
        }

        var (thumbWidth, thumbHeight) = CalculateDimensions(originalBitmap.Width, originalBitmap.Height, MaxThumbnailDimension);
        var thumbInfo = new SKImageInfo(thumbWidth, thumbHeight, originalBitmap.ColorType, originalBitmap.AlphaType);
        using var thumbBitmap = originalBitmap.Resize(thumbInfo, SKFilterQuality.Medium);
        if (thumbBitmap is null)
        {
            throw new InvalidOperationException("Falló la generación de la miniatura de la imagen.");
        }
        using var thumbImage = SKImage.FromBitmap(thumbBitmap);
        using var thumbData = thumbImage.Encode(SKEncodedImageFormat.Jpeg, 80);
        var thumbBytes = thumbData.ToArray();

        return new ProcessedPhotoResult(
            fullBytes,
            thumbBytes,
            fullWidth,
            fullHeight,
            thumbWidth,
            thumbHeight,
            "image/jpeg");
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
