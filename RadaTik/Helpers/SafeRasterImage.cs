using SkiaSharp;

namespace RadaTik.Helpers;

/// <summary>
/// فك صور نقطية بعد التحقق من التوقيع الثنائي. الصيغ المسموحة: PNG وJPEG وGIF وWEBP.
/// TIFF وBMP تُرفضان قبل أي مفكّك، حتى لو سُمّي الملف بامتداد آخر.
/// </summary>
public static class SafeRasterImage
{
    public const int MaxDimension = 8192;
    public const int MaxFileBytes = 20 * 1024 * 1024;

    private static readonly HashSet<SKEncodedImageFormat> AllowedFormats =
    [
        SKEncodedImageFormat.Png,
        SKEncodedImageFormat.Jpeg,
        SKEncodedImageFormat.Gif,
        SKEncodedImageFormat.Webp
    ];

    public static async Task<SKBitmap> LoadAsync(string path, CancellationToken ct = default)
    {
        FileInfo file = new(path);
        if (!file.Exists)
        {
            throw new FileNotFoundException("ملف الصورة غير موجود.", path);
        }

        if (file.Length <= 0 || file.Length > MaxFileBytes)
        {
            throw new UnsupportedRasterImageException("حجم ملف الصورة خارج الحد المسموح.");
        }

        byte[] bytes = await File.ReadAllBytesAsync(path, ct);
        if (!HasAllowedSignature(bytes))
        {
            throw new UnsupportedRasterImageException("صيغة الصورة غير مسموحة.");
        }

        using SKData data = SKData.CreateCopy(bytes);
        using SKCodec codec = SKCodec.Create(data)
            ?? throw new UnsupportedRasterImageException("تعذر قراءة الصورة.");

        if (!AllowedFormats.Contains(codec.EncodedFormat))
        {
            throw new UnsupportedRasterImageException("صيغة الصورة غير مسموحة.");
        }

        SKImageInfo info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || info.Width > MaxDimension || info.Height > MaxDimension)
        {
            throw new UnsupportedRasterImageException("أبعاد الصورة خارج الحد المسموح.");
        }

        SKBitmap? bitmap = SKBitmap.Decode(codec);
        if (bitmap == null || bitmap.Width != info.Width || bitmap.Height != info.Height)
        {
            bitmap?.Dispose();
            throw new UnsupportedRasterImageException("تعذر فك الصورة.");
        }

        return bitmap;
    }

    public static bool TryValidate(ReadOnlySpan<byte> bytes)
    {
        if (!HasAllowedSignature(bytes))
        {
            return false;
        }

        try
        {
            using SKData data = SKData.CreateCopy(bytes.ToArray());
            using SKCodec? codec = SKCodec.Create(data);
            if (codec == null || !AllowedFormats.Contains(codec.EncodedFormat))
            {
                return false;
            }

            SKImageInfo info = codec.Info;
            return info.Width > 0
                && info.Height > 0
                && info.Width <= MaxDimension
                && info.Height <= MaxDimension;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static async Task<byte[]> ReadAndValidateAsync(Stream stream, CancellationToken ct = default)
    {
        using MemoryStream buffer = new();
        await stream.CopyToAsync(buffer, ct);
        byte[] bytes = buffer.ToArray();
        if (bytes.Length <= 0 || bytes.Length > MaxFileBytes || !TryValidate(bytes))
        {
            throw new UnsupportedRasterImageException("صيغة الصورة غير مسموحة.");
        }

        return bytes;
    }

    internal static bool HasAllowedSignature(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8
            && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            return true;
        }

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return true;
        }

        if (bytes.Length >= 6
            && bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F'
            && bytes[3] == (byte)'8' && (bytes[4] == (byte)'7' || bytes[4] == (byte)'9') && bytes[5] == (byte)'a')
        {
            return true;
        }

        if (bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
        {
            return true;
        }

        return false;
    }
}

public sealed class UnsupportedRasterImageException : Exception
{
    public UnsupportedRasterImageException(string message)
        : base(message)
    {
    }
}
