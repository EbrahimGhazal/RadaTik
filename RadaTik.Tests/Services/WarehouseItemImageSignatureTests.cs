using RadaTik.Services.Warehouse;
using Xunit;

namespace RadaTik.Tests.Services;

public class WarehouseItemImageSignatureTests
{
    [Fact]
    public void Matches_AcceptsJpegPngAndWebpHeaders()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0];
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        byte[] webp = "RIFF0000WEBP"u8.ToArray();

        Assert.True(WarehouseItemImageSignatures.Matches(".jpg", jpeg));
        Assert.True(WarehouseItemImageSignatures.Matches(".JPEG", png) == false);
        Assert.True(WarehouseItemImageSignatures.Matches(".png", png));
        Assert.True(WarehouseItemImageSignatures.Matches(".webp", webp));
        Assert.False(WarehouseItemImageSignatures.Matches(".png", jpeg));
        Assert.False(WarehouseItemImageSignatures.IsAllowedExtension(".gif"));
    }
}
