using SkiaSharp;

namespace Erp.MediaWorker.Processing;

public sealed record ImageProcessingResult(int Width, int Height);

public interface IImageProcessor
{
    // Decodes the image, applies its EXIF orientation and encodes it again: the new file carries no EXIF, GPS or other
    // metadata. Null when the bytes are not a decodable image or are above the pixel limit.
    ImageProcessingResult? Sanitize(string inputPath, string outputPath, string contentType, int maxMegapixels);

    bool CreateThumbnail(string inputPath, string outputJpegPath, int maxPixels);
}

public sealed class SkiaImageProcessor : IImageProcessor
{
    private const int Quality = 90;
    private const int ThumbnailQuality = 80;

    public ImageProcessingResult? Sanitize(string inputPath, string outputPath, string contentType, int maxMegapixels)
    {
        using var bitmap = DecodeOriented(inputPath, maxMegapixels);
        if (bitmap is null)
            return null;

        var format = contentType switch
        {
            "image/png" => SKEncodedImageFormat.Png,
            "image/webp" => SKEncodedImageFormat.Webp,
            _ => SKEncodedImageFormat.Jpeg
        };

        var encodable = format == SKEncodedImageFormat.Jpeg ? Flatten(bitmap) : bitmap;
        try
        {
            using var image = SKImage.FromBitmap(encodable);
            using var data = image.Encode(format, Quality);
            if (data is null)
                return null;

            using (var output = File.Create(outputPath))
                data.SaveTo(output);

            return new ImageProcessingResult(bitmap.Width, bitmap.Height);
        }
        finally
        {
            if (!ReferenceEquals(encodable, bitmap))
                encodable.Dispose();
        }
    }

    public bool CreateThumbnail(string inputPath, string outputJpegPath, int maxPixels)
    {
        using var bitmap = DecodeOriented(inputPath, maxMegapixels: 100);
        if (bitmap is null)
            return false;

        var scale = Math.Min(1.0, (double)maxPixels / Math.Max(bitmap.Width, bitmap.Height));
        var width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
        var height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));

        using var resized = bitmap.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        if (resized is null)
            return false;

        using var flat = Flatten(resized);
        using var image = SKImage.FromBitmap(flat);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, ThumbnailQuality);
        if (data is null)
            return false;

        using var output = File.Create(outputJpegPath);
        data.SaveTo(output);
        return true;
    }

    private static SKBitmap? DecodeOriented(string path, int maxMegapixels)
    {
        using var codec = SKCodec.Create(path);
        if (codec is null)
            return null;

        // Checked from the header before any pixel memory is allocated.
        if ((long)codec.Info.Width * codec.Info.Height > maxMegapixels * 1_000_000L)
            return null;

        var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
            return null;

        var origin = codec.EncodedOrigin;
        if (origin == SKEncodedOrigin.TopLeft)
            return decoded;

        using (decoded)
            return ApplyOrigin(decoded, origin);
    }

    // EXIF orientation 2-8: flips and quarter turns, so the stored pixels look the way the camera showed them.
    private static SKBitmap ApplyOrigin(SKBitmap source, SKEncodedOrigin origin)
    {
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var width = swap ? source.Height : source.Width;
        var height = swap ? source.Width : source.Height;

        var result = new SKBitmap(new SKImageInfo(width, height, source.ColorType, source.AlphaType));
        using var canvas = new SKCanvas(result);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Translate(width, 0);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.Translate(width, height);
                canvas.RotateDegrees(180);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Translate(0, height);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(width, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(width, height);
                canvas.RotateDegrees(90);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, height);
                canvas.RotateDegrees(270);
                break;
        }

        canvas.DrawBitmap(source, 0, 0);
        canvas.Flush();
        return result;
    }

    // JPEG has no alpha channel: transparent pixels go on white instead of black.
    private static SKBitmap Flatten(SKBitmap bitmap)
    {
        if (bitmap.AlphaType == SKAlphaType.Opaque)
            return bitmap;

        var flat = new SKBitmap(new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(flat);
        canvas.Clear(SKColors.White);
        canvas.DrawBitmap(bitmap, 0, 0);
        canvas.Flush();
        return flat;
    }
}
