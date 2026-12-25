using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.ViewComponents;

public class ClientPortalNetworkBrandModel
{
    public string? NetworkName { get; set; }
    public string? LogoPath { get; set; }
    public string? PortalLabel { get; set; }
    public bool HasLogo => !string.IsNullOrWhiteSpace(LogoPath);
}

/// <summary>
/// شعار الشركة/الشبكة في رأس الشريط الجانبي لبوابة المشترك أو الموظف.
/// </summary>
public class ClientPortalNetworkBrandViewComponent : ViewComponent
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public ClientPortalNetworkBrandViewComponent(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IViewComponentResult> InvokeAsync(string? portalLabel = null)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Content(string.Empty);
        }

        var user = await _userManager.GetUserAsync(HttpContext.User);
        if (user == null)
        {
            return Content(string.Empty);
        }

        Network? net = null;

        if (HttpContext.User.IsInRole(RoleNames.Client) && user.ClientId is int clientId)
        {
            var client = await _db.Clients
                .AsNoTracking()
                .Include(c => c.Network)
                .Include(c => c.MikroTikServer)
                .FirstOrDefaultAsync(c => c.Id == clientId);

            if (client != null)
            {
                net = client.Network;
                if (net == null && client.MikroTikServer?.NetworkId is int nid)
                {
                    net = await _db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == nid);
                }
            }
        }
        else if (HttpContext.User.IsInRole(RoleNames.CompanyEmployee)
                 || HttpContext.User.IsInRole(RoleNames.EmployeeLegacy)
                 || HttpContext.User.IsInRole(RoleNames.NetworkAdministrator))
        {
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
            if (networkId.HasValue)
            {
                net = await _db.Networks.AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == networkId.Value);
            }
        }

        if (net == null)
        {
            return View(new ClientPortalNetworkBrandModel { PortalLabel = portalLabel });
        }

        string? logoPath = net.LogoPath;
        if (string.IsNullOrWhiteSpace(logoPath) && net.ParentNetworkId.HasValue)
        {
            logoPath = await _db.Networks.AsNoTracking()
                .Where(n => n.Id == net.ParentNetworkId.Value)
                .Select(n => n.LogoPath)
                .FirstOrDefaultAsync();
        }

        return View(new ClientPortalNetworkBrandModel
        {
            NetworkName = net.Name,
            LogoPath = logoPath,
            PortalLabel = portalLabel
        });
    }
}
