using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.ViewModels.Account;

namespace RadaTik.ViewComponents;

public sealed class TwoFactorSettingsViewComponent(
    UserManager<ApplicationUser> userManager,
    IConfiguration configuration) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Content(string.Empty);
        }

        ApplicationUser? user = await userManager.GetUserAsync(HttpContext.User);
        if (user == null)
        {
            return Content(string.Empty);
        }

        IList<string> roles = await userManager.GetRolesAsync(user);
        IReadOnlyList<string> enforced = TwoFactorPolicy.ResolveEnforcedRoles(configuration);
        string returnUrl = HttpContext.Request.Path + HttpContext.Request.QueryString;

        return View(new TwoFactorSettingsViewModel
        {
            Enabled = user.TwoFactorEnabled,
            CanChange = !TwoFactorPolicy.IsRoleEnforced(roles, enforced),
            ReturnUrl = returnUrl
        });
    }
}
