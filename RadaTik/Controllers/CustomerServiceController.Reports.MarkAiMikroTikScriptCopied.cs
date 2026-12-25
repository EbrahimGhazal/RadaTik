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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAiMikroTikScriptCopied(int id, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiMikroTikScripts));
        }

        try
        {
            CustomerServiceMikroTikScriptDraft? draft =
                await _mikroTikScripts.MarkCopiedAsync(networkId.Value, id, ct);
            if (draft == null)
            {
                TempData["Error"] = "المسودة غير موجودة.";
                return RedirectToAction(nameof(AiMikroTikScripts));
            }

            TempData["Success"] = "تم تسجيل النسخ. الصق يدوياً في Winbox Terminal بعد المراجعة.";
            return RedirectToAction(nameof(AiMikroTikScript), new { id });
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(AiMikroTikScript), new { id });
        }
    }
}
