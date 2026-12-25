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
    public async Task<IActionResult> DeleteKnowledge(int id, CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Settings));
        }

        await _aiTeam.DeleteKnowledgeAsync(networkId.Value, id, ct);
        TempData["Success"] = "تم حذف بند المعرفة.";
        return RedirectToAction(nameof(Settings));
    }
}
