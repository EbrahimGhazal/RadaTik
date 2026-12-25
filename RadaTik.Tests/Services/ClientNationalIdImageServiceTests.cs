using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using RadaTik.Helpers;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientNationalIdImageServiceTests
{
    [Fact]
    public void IsOwnedPath_AcceptsOnlySameClientFolder()
    {
        ClientNationalIdImageService sut = new(new StubEnvironment());

        Assert.True(sut.IsOwnedPath("/uploads/client-ids/12/abc.jpg", 12));
        Assert.False(sut.IsOwnedPath("/uploads/client-ids/12/../13/abc.jpg", 12));
        Assert.False(sut.IsOwnedPath("/uploads/client-ids/13/abc.jpg", 12));
        Assert.False(sut.IsOwnedPath("/uploads/receipts/abc.jpg", 12));
    }

    [Fact]
    public async Task SaveAsync_RejectsImagesLargerThanTwoMegabytes()
    {
        ClientNationalIdImageService sut = new(new StubEnvironment());
        await using MemoryStream stream = new(new byte[16]);
        FormFile file = new(stream, 0, ImageUploadRules.MaxNationalIdImageBytes + 1, "image", "id.jpg");

        var result = await sut.SaveAsync(12, file);

        Assert.False(result.IsSuccess);
        Assert.Equal(ImageUploadRules.MaxNationalIdImageSizeMessage, result.ErrorMessage);
    }

    [Fact]
    public async Task SaveAsync_RejectsRenamedNonImage()
    {
        string root = Path.Combine(Path.GetTempPath(), "radatik-id-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        ClientNationalIdImageService sut = new(new StubEnvironment { WebRootPath = root });
        await using MemoryStream stream = new("not-an-image"u8.ToArray());
        FormFile file = new(stream, 0, stream.Length, "image", "id.jpg");

        var result = await sut.SaveAsync(12, file);

        Assert.False(result.IsSuccess);
        Assert.Contains("صيغة الصورة", result.ErrorMessage);
    }

    [Fact]
    public void NationalIdLimit_IsTwoMegabytes()
    {
        Assert.Equal(2 * 1024 * 1024, ImageUploadRules.MaxNationalIdImageBytes);
        Assert.Contains("2 ميغابايت", ImageUploadRules.MaxNationalIdImageSizeMessage);
    }

    private sealed class StubEnvironment : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public string ApplicationName { get; set; } = "test";
        public string EnvironmentName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
