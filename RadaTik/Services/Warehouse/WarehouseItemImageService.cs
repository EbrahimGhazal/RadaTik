using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models.Business;

namespace RadaTik.Services.Warehouse;

public sealed class WarehouseItemImageService(ApplicationDbContext context, IWebHostEnvironment environment)
    : IWarehouseItemImageService
{
    public const string FolderName = "warehouse-items";
    public const int MaxImageCount = 8;
    public int MaxImages => MaxImageCount;

    public async Task<IReadOnlyDictionary<int, string>> GetCoverPathsAsync(
        int companyNetworkId,
        CancellationToken ct = default)
    {
        List<CoverRow> rows = await context.WarehouseItemImages
            .AsNoTracking()
            .Where(i => i.CompanyNetworkId == companyNetworkId)
            .OrderBy(i => i.WarehouseItemId)
            .ThenBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .Select(i => new CoverRow(i.WarehouseItemId, i.PublicPath))
            .ToListAsync(ct);

        Dictionary<int, string> covers = new();
        foreach (CoverRow row in rows)
        {
            covers.TryAdd(row.ItemId, row.PublicPath);
        }

        return covers;
    }

    public async Task<ServiceResult<string>> AddAsync(
        int companyNetworkId,
        int itemId,
        IReadOnlyList<IFormFile>? files,
        string? userId,
        CancellationToken ct = default)
    {
        List<IFormFile> selected = files?
            .Where(f => f is { Length: > 0 })
            .ToList() ?? [];
        if (selected.Count == 0)
        {
            return ServiceResult.Fail<string>("اختر صورة واحدة على الأقل.");
        }

        bool itemExists = await context.WarehouseItems
            .AsNoTracking()
            .AnyAsync(i => i.Id == itemId && i.CompanyNetworkId == companyNetworkId, ct);
        if (!itemExists)
        {
            return ServiceResult.Fail<string>("المادة غير موجودة.");
        }

        int existing = await context.WarehouseItemImages
            .CountAsync(i => i.WarehouseItemId == itemId && i.CompanyNetworkId == companyNetworkId, ct);
        if (existing >= MaxImages)
        {
            return ServiceResult.Fail<string>($"الحد الأقصى {MaxImages} صور لكل مادة.");
        }

        int room = MaxImages - existing;
        int sort = await context.WarehouseItemImages
            .Where(i => i.WarehouseItemId == itemId)
            .MaxAsync(i => (int?)i.SortOrder, ct) ?? 0;

        List<string> savedPaths = [];
        int rejected = 0;
        int skippedForLimit = 0;
        try
        {
            foreach (IFormFile file in selected)
            {
                if (savedPaths.Count >= room)
                {
                    skippedForLimit++;
                    continue;
                }

                if (!TryPrepare(file, out string extension, out _))
                {
                    rejected++;
                    continue;
                }

                string publicPath = await SaveFileAsync(companyNetworkId, itemId, file, extension, ct);
                savedPaths.Add(publicPath);
                sort++;
                context.WarehouseItemImages.Add(new WarehouseItemImage
                {
                    CompanyNetworkId = companyNetworkId,
                    WarehouseItemId = itemId,
                    PublicPath = publicPath,
                    OriginalFileName = TrimFileName(file.FileName),
                    SortOrder = sort,
                    CreatedByUserId = userId,
                    CreatedAt = DateTime.UtcNow
                });
            }

            if (savedPaths.Count == 0)
            {
                return ServiceResult.Fail<string>(rejected > 0
                    ? "لم تُقبل الصور. استخدم JPG أو PNG أو WEBP بحجم لا يتجاوز 3 ميغابايت."
                    : "تعذر حفظ الصور.");
            }

            await context.SaveChangesAsync(ct);
        }
        catch
        {
            foreach (string path in savedPaths)
            {
                DeleteOwned(path, companyNetworkId, itemId);
            }

            throw;
        }

        string message = savedPaths.Count == 1
            ? "تمت إضافة صورة واحدة."
            : $"تمت إضافة {savedPaths.Count} صور.";
        if (rejected > 0)
        {
            message += $" تم تجاهل {rejected} ملفاً غير صالح.";
        }

        if (skippedForLimit > 0)
        {
            message += $" تجاوزت الحد ({MaxImages} صور) فبقيت {skippedForLimit} دون حفظ.";
        }

        return ServiceResult.Ok(message);
    }

    public async Task<ServiceResult> DeleteAsync(
        int companyNetworkId,
        int itemId,
        int imageId,
        CancellationToken ct = default)
    {
        WarehouseItemImage? image = await context.WarehouseItemImages
            .FirstOrDefaultAsync(
                i => i.Id == imageId && i.WarehouseItemId == itemId && i.CompanyNetworkId == companyNetworkId,
                ct);
        if (image == null)
        {
            return ServiceResult.Fail("الصورة غير موجودة.");
        }

        string publicPath = image.PublicPath;
        context.WarehouseItemImages.Remove(image);
        await context.SaveChangesAsync(ct);
        DeleteOwned(publicPath, companyNetworkId, itemId);
        return ServiceResult.Ok();
    }

    private static bool TryPrepare(IFormFile file, out string extension, out string? error)
    {
        extension = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? string.Empty;
        if (ImageUploadRules.IsTooLarge(file))
        {
            error = ImageUploadRules.MaxImageSizeMessage;
            return false;
        }

        if (!WarehouseItemImageSignatures.IsAllowedExtension(extension))
        {
            error = "صيغة الصورة غير مدعومة.";
            return false;
        }

        using Stream stream = file.OpenReadStream();
        byte[] header = new byte[12];
        int read = stream.Read(header, 0, header.Length);
        if (!WarehouseItemImageSignatures.Matches(extension, header.AsSpan(0, read)))
        {
            error = "محتوى الملف ليس صورة مدعومة.";
            return false;
        }

        error = null;
        return true;
    }

    private async Task<string> SaveFileAsync(
        int companyNetworkId,
        int itemId,
        IFormFile file,
        string extension,
        CancellationToken ct)
    {
        string webRoot = environment.WebRootPath
            ?? throw new InvalidOperationException("مسار الملفات العامة غير مهيأ.");
        string folder = Path.Combine(
            webRoot,
            "uploads",
            FolderName,
            companyNetworkId.ToString(CultureInfo.InvariantCulture),
            itemId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);

        string fileName = $"{Guid.NewGuid():N}{extension}";
        string fullPath = Path.Combine(folder, fileName);
        try
        {
            await using FileStream output = new(fullPath, FileMode.Create);
            await file.CopyToAsync(output, ct);
        }
        catch
        {
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            throw;
        }

        return $"/uploads/{FolderName}/{companyNetworkId}/{itemId}/{fileName}";
    }

    private void DeleteOwned(string? publicPath, int companyNetworkId, int itemId)
    {
        if (!IsOwnedPath(publicPath, companyNetworkId, itemId) || string.IsNullOrWhiteSpace(environment.WebRootPath))
        {
            return;
        }

        string relative = publicPath!.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        string fullPath = Path.Combine(environment.WebRootPath, relative);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }

    private static bool IsOwnedPath(string? publicPath, int companyNetworkId, int itemId)
    {
        if (string.IsNullOrWhiteSpace(publicPath) || companyNetworkId <= 0 || itemId <= 0)
        {
            return false;
        }

        string normalized = publicPath.Replace('\\', '/');
        string prefix = $"/uploads/{FolderName}/{companyNetworkId}/{itemId}/";
        return normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && !normalized.Contains("..", StringComparison.Ordinal);
    }

    private static string? TrimFileName(string? fileName)
    {
        string? name = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return name.Length <= 180 ? name : name[..180];
    }

    private sealed record CoverRow(int ItemId, string PublicPath);
}
