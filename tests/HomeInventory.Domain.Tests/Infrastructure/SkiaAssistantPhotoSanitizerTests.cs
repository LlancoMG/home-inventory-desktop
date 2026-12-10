using System.Text;
using HomeInventory.Application.Assistant;
using HomeInventory.Infrastructure.Storage;
using SkiaSharp;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class SkiaAssistantPhotoSanitizerTests
{
    [Fact]
    public void Sanitize_LargeImageWithMetadata_ResizesTo1600AndStripsExif()
    {
        var raw_jpeg = CreateJpegBytes(2400, 1200, SKColors.SteelBlue);
        var jpeg_with_exif = InjectApp1Segment(raw_jpeg, "Exif\0\0GPS-LAT-34.6037");
        var sanitizer = new SkiaAssistantPhotoSanitizer();

        var result = sanitizer.Sanitize(new AssistantPhotoContent(jpeg_with_exif, "image/jpeg"));

        Assert.True(result.IsSuccess);
        var sanitized = result.Value!;
        Assert.Equal("image/jpeg", sanitized.MimeType);
        Assert.True(sanitized.JpegBytes.Length > 0);

        using var decoded = SKBitmap.Decode(sanitized.JpegBytes);
        Assert.NotNull(decoded);
        Assert.Equal(1600, decoded.Width);
        Assert.Equal(800, decoded.Height);

        var marker_bytes = Encoding.ASCII.GetBytes("GPS-LAT-34.6037");
        Assert.False(ContainsSequence(sanitized.JpegBytes, marker_bytes));
    }

    [Fact]
    public void Sanitize_EmptyBytes_ReturnsPhotoEmpty()
    {
        var sanitizer = new SkiaAssistantPhotoSanitizer();

        var result = sanitizer.Sanitize(new AssistantPhotoContent([], "image/jpeg"));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.PhotoEmpty", result.Error!.Code);
    }

    [Fact]
    public void Sanitize_OversizedBytes_ReturnsPhotoTooLarge()
    {
        var sanitizer = new SkiaAssistantPhotoSanitizer();
        var too_large = new byte[SkiaAssistantPhotoSanitizer.maximum_photo_bytes + 1];

        var result = sanitizer.Sanitize(new AssistantPhotoContent(too_large, "image/jpeg"));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.PhotoTooLarge", result.Error!.Code);
    }

    [Fact]
    public void Sanitize_NonImageMimeType_ReturnsPhotoUnsupported()
    {
        var sanitizer = new SkiaAssistantPhotoSanitizer();
        var bytes = CreateJpegBytes(100, 100, SKColors.Green);

        var result = sanitizer.Sanitize(new AssistantPhotoContent(bytes, "application/pdf"));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.PhotoUnsupported", result.Error!.Code);
    }

    [Fact]
    public void Sanitize_OctetStreamWithValidJpeg_ReturnsSanitizedJpeg()
    {
        var sanitizer = new SkiaAssistantPhotoSanitizer();
        var bytes = CreateJpegBytes(100, 100, SKColors.Green);

        var result = sanitizer.Sanitize(
            new AssistantPhotoContent(bytes, "application/octet-stream"));

        Assert.True(result.IsSuccess);
        Assert.Equal("image/jpeg", result.Value!.MimeType);
    }

    [Fact]
    public void Sanitize_CorruptBytes_ReturnsPhotoUnsupported()
    {
        var sanitizer = new SkiaAssistantPhotoSanitizer();

        var result = sanitizer.Sanitize(new AssistantPhotoContent([1, 2, 3, 4, 5], "image/jpeg"));

        Assert.True(result.IsFailure);
        Assert.Equal("AssistantModel.PhotoUnsupported", result.Error!.Code);
    }

    [Fact]
    public void Sanitize_SmallPngImage_ConvertsToJpegPreservingDimensions()
    {
        var sanitizer = new SkiaAssistantPhotoSanitizer();
        using var bitmap = new SKBitmap(320, 240);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Coral);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        var result = sanitizer.Sanitize(new AssistantPhotoContent(data.ToArray(), "image/png"));

        Assert.True(result.IsSuccess);
        Assert.Equal("image/jpeg", result.Value!.MimeType);
        using var decoded = SKBitmap.Decode(result.Value.JpegBytes);
        Assert.Equal(320, decoded.Width);
        Assert.Equal(240, decoded.Height);
    }

    [Fact]
    public void Crop_BoundingBox_ReturnsRegionWithMargin()
    {
        var sanitizer = new SkiaAssistantPhotoSanitizer();
        var photo = new AssistantPhotoContent(CreateJpegBytes(1000, 500, SKColors.Orange), "image/jpeg");

        var result = sanitizer.Crop(photo, new AssistantBoundingBox(200, 100, 600, 500));

        Assert.True(result.IsSuccess);
        Assert.Equal("image/jpeg", result.Value!.MimeType);
        using var decoded = SKBitmap.Decode(result.Value.JpegBytes);
        // 400 px de ancho y 200 px de alto, más un 6 % de margen por lado.
        Assert.Equal(448, decoded.Width);
        Assert.Equal(224, decoded.Height);
    }

    [Fact]
    public void Crop_BoxAtEdge_StaysInsideImage()
    {
        var sanitizer = new SkiaAssistantPhotoSanitizer();
        var photo = new AssistantPhotoContent(CreateJpegBytes(400, 400, SKColors.Orange), "image/jpeg");

        var result = sanitizer.Crop(photo, new AssistantBoundingBox(0, 0, 1000, 1000));

        using var decoded = SKBitmap.Decode(result.Value!.JpegBytes);
        Assert.Equal(400, decoded.Width);
        Assert.Equal(400, decoded.Height);
    }

    [Fact]
    public void Crop_CorruptBytes_ReturnsPhotoUnsupported()
    {
        var sanitizer = new SkiaAssistantPhotoSanitizer();

        var result = sanitizer.Crop(
            new AssistantPhotoContent([1, 2, 3, 4], "image/jpeg"),
            new AssistantBoundingBox(0, 0, 500, 500));

        Assert.Equal(AssistantModelErrors.PhotoUnsupported.Code, result.Error!.Code);
    }

    private static byte[] CreateJpegBytes(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(color);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 95);
        return data.ToArray();
    }

    private static byte[] InjectApp1Segment(byte[] jpeg_bytes, string payload_ascii)
    {
        var payload = Encoding.ASCII.GetBytes(payload_ascii);
        var segment_length = payload.Length + 2;
        using var stream = new MemoryStream();
        stream.Write(jpeg_bytes, 0, 2); // SOI (FF D8)
        stream.WriteByte(0xFF);
        stream.WriteByte(0xE1); // APP1
        stream.WriteByte((byte)(segment_length >> 8));
        stream.WriteByte((byte)(segment_length & 0xFF));
        stream.Write(payload, 0, payload.Length);
        stream.Write(jpeg_bytes, 2, jpeg_bytes.Length - 2);
        return stream.ToArray();
    }

    private static bool ContainsSequence(byte[] haystack, byte[] needle) =>
        haystack.AsSpan().IndexOf(needle) >= 0;
}
