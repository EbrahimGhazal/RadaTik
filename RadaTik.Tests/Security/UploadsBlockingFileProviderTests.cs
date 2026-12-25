using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public sealed class UploadsBlockingFileProviderTests
{
    [Theory]
    [InlineData("uploads")]
    [InlineData("/uploads/client-ids/1/a.jpg")]
    [InlineData("uploads/receipts/a.png")]
    public void IsUploadsPath_DetectsUploadRoots(string path)
    {
        Assert.True(UploadsBlockingFileProvider.IsUploadsPath(path));
    }

    [Theory]
    [InlineData("css/main.css")]
    [InlineData("app/index.html")]
    public void IsUploadsPath_AllowsPublicAssets(string path)
    {
        Assert.False(UploadsBlockingFileProvider.IsUploadsPath(path));
    }
}
