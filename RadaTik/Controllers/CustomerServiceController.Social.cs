using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.CustomerService;
using RadaTik.ViewModels.CustomerService;

namespace RadaTik.Controllers;

public partial class CustomerServiceController
{
    [HttpGet]
    public async Task<IActionResult> SocialPosts(string? status, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction("Index", "Dashboard");
        }

        SocialPostStatus? filter = null;
        if (!string.IsNullOrWhiteSpace(status)
            && Enum.TryParse(status, ignoreCase: true, out SocialPostStatus parsed))
        {
            filter = parsed;
        }

        IReadOnlyList<CustomerServiceSocialPost> posts = await _socialPosts.ListAsync(networkId.Value, filter, ct);
        ViewData["Title"] = "منشورات السوشال";
        ViewBag.StatusFilter = status ?? "all";
        return View("~/Views/CustomerService/SocialPosts.cshtml", posts);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSocialPost(
        string topic,
        string? detail,
        SocialPostKind kind,
        SocialPostPlatform platform,
        SocialPostFormat format,
        SocialPostTheme theme,
        CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(SocialPosts));
        }

        string cleaned = (topic ?? string.Empty).Trim();
        if (cleaned.Length < 3)
        {
            TempData["Error"] = "اكتب موضوع المنشور (3 أحرف على الأقل).";
            return RedirectToAction(nameof(SocialPosts));
        }

        // حالة واتساب → ستوري تلقائياً إن بقي الحجم مربعاً بالخطأ
        if (platform == SocialPostPlatform.WhatsApp
            && format == SocialPostFormat.Square1080
            && kind is SocialPostKind.Greeting or SocialPostKind.PaymentDue)
        {
            format = SocialPostFormat.StoryReel;
        }

        CustomerServiceSocialPost post = await _socialPosts.CreateDraftAsync(new CreateSocialPostCommand
        {
            NetworkId = networkId.Value,
            Topic = cleaned,
            Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim(),
            Kind = kind,
            Platform = platform,
            Format = format,
            Theme = theme
        }, ct);

        TempData["Success"] = $"تم إنشاء مسودة المنشور #{post.Id} (شعار + نص{(kind is SocialPostKind.PaymentDue or SocialPostKind.Offer ? " + أسعار الباقات" : "")}).";
        return RedirectToAction(nameof(SocialPosts));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetSocialPostStatus(int id, SocialPostStatus status, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(SocialPosts));
        }

        bool ok = await _socialPosts.SetStatusAsync(networkId.Value, id, status, ct);
        TempData[ok ? "Success" : "Error"] = ok ? "تم تحديث حالة المنشور." : "المنشور غير موجود.";
        return RedirectToAction(nameof(SocialPosts));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSocialPost(int id, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(SocialPosts));
        }

        bool ok = await _socialPosts.DeleteAsync(networkId.Value, id, ct);
        TempData[ok ? "Success" : "Error"] = ok ? "تم حذف المنشور." : "المنشور غير موجود.";
        return RedirectToAction(nameof(SocialPosts));
    }
}
