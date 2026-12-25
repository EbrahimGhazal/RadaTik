using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using RadaTik.Helpers;

namespace RadaTik.Services.PriceOffers;

public interface IPriceOfferImageService
{
    Task<(bool Ok, string? RelativePath, string? Error)> SaveAsync(
        int companyNetworkId,
        int offerId,
        IFormFile file,
        CancellationToken ct = default);

    void TryDelete(string? relativePath);
}

public sealed class PriceOfferImageService(IWebHostEnvironment env) : IPriceOfferImageService
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    public async Task<(bool Ok, string? RelativePath, string? Error)> SaveAsync(
        int companyNetworkId,
        int offerId,
        IFormFile file,
        CancellationToken ct = default)
    {
        if (file == null || file.Length <= 0)
        {
            return (false, null, "اختر صورة للعرض.");
        }

        if (ImageUploadRules.IsTooLarge(file))
        {
            return (false, null, ImageUploadRules.MaxImageSizeMessage);
        }

        string ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
        {
            return (false, null, "صيغة الصورة غير مدعومة. استخدم JPG أو PNG أو WEBP.");
        }

        string relativeDir = Path.Combine("uploads", "price-offers", companyNetworkId.ToString(), offerId.ToString())
            .Replace('\\', '/');
        string absoluteDir = Path.Combine(env.WebRootPath ?? "wwwroot", "uploads", "price-offers",
            companyNetworkId.ToString(), offerId.ToString());
        Directory.CreateDirectory(absoluteDir);

        string fileName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        string absolutePath = Path.Combine(absoluteDir, fileName);
        await using (FileStream stream = new(absolutePath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await file.CopyToAsync(stream, ct);
        }

        string relativePath = "/" + Path.Combine(relativeDir, fileName).Replace('\\', '/');
        return (true, relativePath, null);
    }

    public void TryDelete(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || !relativePath.StartsWith("/uploads/price-offers/", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            string absolute = Path.Combine(
                env.WebRootPath ?? "wwwroot",
                relativePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(absolute))
            {
                File.Delete(absolute);
            }
        }
        catch
        {
            // best-effort cleanup
        }
    }
}
