using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceSocialPostService(
    ApplicationDbContext db,
    ISocialPostComposerService composer,
    ISocialPostCopyWriter copyWriter,
    IWebHostEnvironment environment) : ICustomerServiceSocialPostService
{
    public async Task<CustomerServiceSocialPost> CreateDraftAsync(
        CreateSocialPostCommand command,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(command.NetworkId, ct);
        Network company = await db.Networks.AsNoTracking()
            .Where(n => n.Id == companyId)
            .Select(n => new Network { Id = n.Id, Name = n.Name, LogoPath = n.LogoPath })
            .FirstAsync(ct);

        string companyName = string.IsNullOrWhiteSpace(company.Name) ? "RADATIK" : company.Name.Trim();
        string topic = string.IsNullOrWhiteSpace(command.Topic)
            ? (command.Headline ?? command.Caption ?? "إعلان")
            : command.Topic.Trim();

        SocialPostKind kind = command.Kind != SocialPostKind.General
            ? command.Kind
            : InferKind(topic, command.Detail);

        IReadOnlyList<string> packageLines = kind is SocialPostKind.PaymentDue or SocialPostKind.Offer
            ? await LoadPackageLinesAsync(companyId, ct)
            : [];

        SocialPostCopyResult copy = await copyWriter.WriteAsync(new SocialPostCopyRequest
        {
            NetworkId = companyId,
            CompanyName = companyName,
            Kind = kind,
            Topic = topic,
            Detail = command.Detail,
            PackageLines = packageLines
        }, ct);

        // إن مرّر الـ AI headline/caption صريحة نفضّلها مع الإبقاء على body من الباقات
        string headline = Truncate(
            FirstNonEmpty(command.Headline, copy.Headline, topic)!, 500);
        string caption = Truncate(
            FirstNonEmpty(command.Caption, copy.Caption, headline)!, 2000);
        string? hashtags = FirstNonEmpty(command.Hashtags, copy.Hashtags);
        string? subheadline = FirstNonEmpty(command.Subheadline, copy.Subheadline);
        IReadOnlyList<string> bodyLines = copy.BodyLines.Count > 0 ? copy.BodyLines : packageLines;

        SocialPostComposeResult composed = await composer.ComposeAsync(new SocialPostComposeRequest
        {
            NetworkId = companyId,
            CompanyName = companyName,
            Headline = headline,
            Subheadline = subheadline,
            BadgeText = copy.BadgeText,
            FooterNote = copy.FooterNote,
            BodyLines = bodyLines,
            Kind = kind,
            NetworkLogoRelativePath = company.LogoPath,
            Format = command.Format,
            Theme = command.Theme
        }, ct);

        var row = new CustomerServiceSocialPost
        {
            NetworkId = companyId,
            CreatedByAiAgentId = command.AiAgentId,
            ConversationId = command.ConversationId,
            Platform = command.Platform,
            Format = command.Format,
            Theme = command.Theme,
            HeadlineOnImage = Truncate(headline, 500),
            Caption = caption,
            Hashtags = string.IsNullOrWhiteSpace(hashtags) ? null : Truncate(hashtags.Trim(), 500),
            ImageRelativePath = composed.ImageRelativePath,
            Status = SocialPostStatus.Draft,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.CustomerServiceSocialPosts.Add(row);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<IReadOnlyList<CustomerServiceSocialPost>> ListAsync(
        int networkId,
        SocialPostStatus? status = null,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        IQueryable<CustomerServiceSocialPost> q = db.CustomerServiceSocialPosts.AsNoTracking()
            .Where(p => p.NetworkId == companyId);
        if (status.HasValue)
        {
            q = q.Where(p => p.Status == status.Value);
        }

        return await q.OrderByDescending(p => p.CreatedAtUtc).Take(100).ToListAsync(ct);
    }

    public async Task<CustomerServiceSocialPost?> GetAsync(int networkId, int postId, CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        return await db.CustomerServiceSocialPosts.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == postId && p.NetworkId == companyId, ct);
    }

    public async Task<bool> SetStatusAsync(
        int networkId,
        int postId,
        SocialPostStatus status,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        CustomerServiceSocialPost? row = await db.CustomerServiceSocialPosts
            .FirstOrDefaultAsync(p => p.Id == postId && p.NetworkId == companyId, ct);
        if (row == null)
        {
            return false;
        }

        row.Status = status;
        if (status == SocialPostStatus.Ready && row.ReadyAtUtc == null)
        {
            row.ReadyAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DeleteAsync(int networkId, int postId, CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        CustomerServiceSocialPost? row = await db.CustomerServiceSocialPosts
            .FirstOrDefaultAsync(p => p.Id == postId && p.NetworkId == companyId, ct);
        if (row == null)
        {
            return false;
        }

        string? imageRelative = row.ImageRelativePath;
        db.CustomerServiceSocialPosts.Remove(row);
        await db.SaveChangesAsync(ct);
        TryDeleteImageFile(imageRelative);
        return true;
    }

    private async Task<IReadOnlyList<string>> LoadPackageLinesAsync(int companyId, CancellationToken ct)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, companyId);
        var rows = await db.Profiles.AsNoTracking()
            .Where(p => p.IsActive && p.NetworkId != null && scope.Contains(p.NetworkId.Value) && p.Price > 0)
            .OrderBy(p => p.Price)
            .ThenBy(p => p.Name)
            .Select(p => new { p.Name, p.Price, p.VATPercentage, p.DownloadSpeed, p.DownloadSpeedUnit })
            .Take(12)
            .ToListAsync(ct);

        // تمييز فريد بالاسم+سعر لتجنّب تكرار نفس الباقة عبر شبكات فرعية
        return rows
            .GroupBy(p => $"{p.Name}|{p.Price}|{p.VATPercentage}")
            .Select(g => g.First())
            .Take(8)
            .Select(p =>
            {
                decimal withVat = p.Price * (1 + p.VATPercentage / 100m);
                string speed = $"{p.DownloadSpeed} {p.DownloadSpeedUnit}";
                return $"{p.Name} ({speed}): {withVat:N0} ل.س";
            })
            .ToList();
    }

    internal static SocialPostKind InferKind(string? topic, string? detail)
    {
        string m = $"{topic} {detail}".ToLowerInvariant();
        if (ContainsAny(m, "تسديد", "تجديد", "فاتورة", "استحقاق", "موعد دفع", "payment", "due"))
        {
            return SocialPostKind.PaymentDue;
        }

        if (ContainsAny(m, "تهنئة", "عيد", "مناسب", "وطني", "ديني", "رمضان", "فطر", "أضحى", "استقلال", "greeting", "مبروك"))
        {
            return SocialPostKind.Greeting;
        }

        if (ContainsAny(m, "عرض", "تخفيض", "خصم", "مجاني", "برومو", "offer", "discount", "promo"))
        {
            return SocialPostKind.Offer;
        }

        return SocialPostKind.General;
    }

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (string n in needles)
        {
            if (haystack.Contains(n, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void TryDeleteImageFile(string? imageRelativePath)
    {
        if (string.IsNullOrWhiteSpace(imageRelativePath) || string.IsNullOrWhiteSpace(environment.WebRootPath))
        {
            return;
        }

        try
        {
            string relative = imageRelativePath.Trim().TrimStart('~').Replace('\\', '/');
            if (relative.StartsWith('/'))
            {
                relative = relative[1..];
            }

            if (relative.Contains("..", StringComparison.Ordinal))
            {
                return;
            }

            if (!relative.StartsWith("uploads/social-posts/", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string abs = Path.GetFullPath(Path.Combine(environment.WebRootPath, relative.Replace('/', Path.DirectorySeparatorChar)));
            string root = Path.GetFullPath(environment.WebRootPath);
            if (!abs.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(abs))
            {
                return;
            }

            File.Delete(abs);
        }
        catch
        {
            // الحذف من قاعدة البيانات يكفي؛ فشل ملف الصورة غير حرج
        }
    }

    private async Task<int> ResolveCompanyNetworkIdAsync(int selectedNetworkId, CancellationToken ct)
    {
        var selected = await db.Networks.AsNoTracking()
            .Where(n => n.Id == selectedNetworkId)
            .Select(n => new { n.Id, n.ParentNetworkId })
            .FirstOrDefaultAsync(ct);
        if (selected == null)
        {
            return selectedNetworkId;
        }

        return selected.ParentNetworkId ?? selected.Id;
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (string? v in values)
        {
            if (!string.IsNullOrWhiteSpace(v))
            {
                return v.Trim();
            }
        }

        return null;
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
