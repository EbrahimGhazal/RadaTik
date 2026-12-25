using RadaTik.Helpers;
using SkiaSharp;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class SafeRasterImageTests
{
    [Fact]
    public async Task LoadAsync_ReadsPng()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
        try
        {
            WritePng(path, 2, 2);
            using SKBitmap loaded = await SafeRasterImage.LoadAsync(path);
            Assert.Equal(2, loaded.Width);
            Assert.Equal(2, loaded.Height);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LoadAsync_RejectsTiffEvenWhenNamedPng()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
        try
        {
            // ترويسة TIFF صغيرة: II*\0
            await File.WriteAllBytesAsync(path, [0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00]);
            await Assert.ThrowsAsync<UnsupportedRasterImageException>(() => SafeRasterImage.LoadAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LoadAsync_RejectsBmpPaletteBombNamedPng()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
        try
        {
            byte[] bmp = Convert.FromHexString(
                "424D3E00000000000000F0FFFF7F28000000020000000200000001000100000000000000000000000000" +
                "000000000000001C000000000000000000000000");
            await File.WriteAllBytesAsync(path, bmp);
            await Assert.ThrowsAsync<UnsupportedRasterImageException>(() => SafeRasterImage.LoadAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void WritePng(string path, int width, int height)
    {
        using SKBitmap bitmap = new(width, height);
        bitmap.Erase(SKColors.White);
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        using FileStream stream = File.Create(path);
        data.SaveTo(stream);
    }
}
