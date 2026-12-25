using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.MikroTik;

namespace RadaTik.Controllers;

public partial class MikroTikServersController
{
    [RequirePermission("MikroTikServers.Edit")]
    public async Task<IActionResult> Backup(int? id)
    {
        (MikroTikServer? server, IActionResult? failure) = await FindServerForBackupAsync(id);
        if (failure is not null || server is null)
        {
            return failure ?? NotFound();
        }

        ViewBag.SuggestedFileName = MikroTikBackupNames.BuildDownloadFileName(
            MikroTikBackupNames.FallbackServerType,
            server.Name,
            SubscriptionCutoff.Now());
        return View(server);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("MikroTikServers.Edit")]
    public async Task<IActionResult> DownloadBackup(int id, CancellationToken cancellationToken)
    {
        (MikroTikServer? server, IActionResult? failure) = await FindServerForBackupAsync(id);
        if (failure is not null || server is null)
        {
            return failure ?? NotFound();
        }

        try
        {
            MikroTikBackupDownload file = await _serverBackup.CreateBackupAsync(server, cancellationToken);
            return File(file.Content, "application/octet-stream", file.FileName);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "تعذر إنشاء نسخة السيرفر {ServerId}", id);
            TempData["Error"] = ex.Message;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "فشل إنشاء نسخة السيرفر {ServerId}", id);
            TempData["Error"] = MikroTikErrorFormatter.Format("تعذر إنشاء النسخة", ex);
        }

        return RedirectToAction(nameof(Backup), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("MikroTikServers.Edit")]
    [RequestSizeLimit(20_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 20_000_000)]
    public async Task<IActionResult> RestoreBackup(
        int id,
        IFormFile? backupFile,
        string? backupPassword,
        bool confirmRestore,
        CancellationToken cancellationToken)
    {
        (MikroTikServer? server, IActionResult? failure) = await FindServerForBackupAsync(id);
        if (failure is not null || server is null)
        {
            return failure ?? NotFound();
        }

        if (!confirmRestore)
        {
            TempData["Error"] = "أكّد أنك تريد استعادة النسخة قبل المتابعة. الاستعادة تعيد تشغيل السيرفر وتستبدل إعداداته.";
            return RedirectToAction(nameof(Backup), new { id });
        }

        if (backupFile is null || backupFile.Length == 0)
        {
            TempData["Error"] = "اختر ملف النسخة أولاً.";
            return RedirectToAction(nameof(Backup), new { id });
        }

        if (backupPassword is { Length: > 128 })
        {
            TempData["Error"] = "كلمة مرور النسخة طويلة جداً.";
            return RedirectToAction(nameof(Backup), new { id });
        }

        try
        {
            await using Stream stream = backupFile.OpenReadStream();
            await _serverBackup.RestoreBackupAsync(
                server,
                stream,
                backupFile.FileName,
                backupPassword,
                cancellationToken);
            TempData["Success"] = "بدأت استعادة النسخة. سيعيد السيرفر تشغيل نفسه خلال لحظات، وقد ينقطع الاتصال به حتى يكتمل الإقلاع.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "تعذر استعادة نسخة السيرفر {ServerId}", id);
            TempData["Error"] = ex.Message;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "فشلت استعادة نسخة السيرفر {ServerId}", id);
            TempData["Error"] = MikroTikErrorFormatter.Format("تعذر استعادة النسخة", ex);
        }

        return RedirectToAction(nameof(Backup), new { id });
    }

    private async Task<(MikroTikServer? Server, IActionResult? Failure)> FindServerForBackupAsync(int? id)
    {
        if (id is null)
        {
            return (null, RedirectToAction(nameof(Index)));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (user is null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return (null, RedirectToAction("Index", "Network"));
        }

        MikroTikServer? server = await _context.MikroTikServers
            .FirstOrDefaultAsync(s => s.Id == id && s.NetworkId == networkId.Value);
        return server is null ? (null, NotFound()) : (server, null);
    }
}
