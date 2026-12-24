using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Data;
using global::RadaTik.Models;
using global::RadaTik.Models.NetworkAccess;
using global::RadaTik.Security;
using global::RadaTik.Services.NetworkAccess;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkAdministrator)]
public sealed class NetworkAccessController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly INetworkAccessService _access;

    public NetworkAccessController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        INetworkAccessService access)
    {
        _context = context;
        _userManager = userManager;
        _access = access;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? serverId, CancellationToken ct)
    {
        if (!await TryLoadScopeAsync(ct))
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        int companyNetworkId = (int)ViewBag.CompanyNetworkId;
        ViewBag.Subnets = await _access.ListSubnetsAsync(companyNetworkId, ct);
        await LoadLivePoolsAsync(serverId, ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSubnet(
        string name,
        string cidr,
        string? gateway,
        int? vlan,
        string? notes,
        CancellationToken ct)
    {
        if (!await TryLoadScopeAsync(ct))
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        NetworkAccessOperationResult result = await _access.CreateSubnetAsync(
            (int)ViewBag.CompanyNetworkId, name, cidr, gateway, vlan, notes, ct);
        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSubnet(int id, CancellationToken ct)
    {
        if (!await TryLoadScopeAsync(ct))
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        NetworkAccessOperationResult result = await _access.DeleteSubnetAsync((int)ViewBag.CompanyNetworkId, id, ct);
        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Allocate(
        int subnetId,
        string? address,
        string label,
        int? clientId,
        string? notes,
        CancellationToken ct)
    {
        if (!await TryLoadScopeAsync(ct))
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        NetworkAccessOperationResult result = await _access.AllocateAsync(
            (int)ViewBag.CompanyNetworkId, subnetId, address, label, clientId, notes, ct);
        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Release(int id, CancellationToken ct)
    {
        if (!await TryLoadScopeAsync(ct))
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        NetworkAccessOperationResult result = await _access.ReleaseAsync((int)ViewBag.CompanyNetworkId, id, ct);
        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Hotspot(int? serverId, CancellationToken ct)
    {
        if (!await TryLoadScopeAsync(ct))
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        MikroTikServer? server = await ResolveServerAsync(serverId, ct);
        ViewBag.HotspotServers = MikroTikLiveReadResultEmpty();
        ViewBag.HotspotUsers = MikroTikLiveReadResultEmpty();
        ViewBag.HotspotActive = MikroTikLiveReadResultEmpty();
        if (server != null)
        {
            ViewBag.HotspotServers = await _access.ReadHotspotServersAsync(server, ct);
            ViewBag.HotspotUsers = await _access.ReadHotspotUsersAsync(server, ct);
            ViewBag.HotspotActive = await _access.ReadHotspotActiveAsync(server, ct);
        }

        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Radius(int? serverId, CancellationToken ct)
    {
        if (!await TryLoadScopeAsync(ct))
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        ViewBag.Endpoints = await _access.ListRadiusEndpointsAsync((int)ViewBag.CompanyNetworkId, ct);
        ViewBag.LiveRadius = MikroTikLiveReadResultEmpty();
        MikroTikServer? server = await ResolveServerAsync(serverId, ct);
        if (server != null)
        {
            ViewBag.LiveRadius = await _access.ReadRadiusClientsAsync(server, ct);
        }

        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRadius(
        string name,
        string host,
        int authPort,
        int accountingPort,
        string? secret,
        string? notes,
        CancellationToken ct)
    {
        if (!await TryLoadScopeAsync(ct))
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        NetworkAccessOperationResult result = await _access.SaveRadiusEndpointAsync(
            (int)ViewBag.CompanyNetworkId,
            name,
            host,
            authPort <= 0 ? 1812 : authPort,
            accountingPort <= 0 ? 1813 : accountingPort,
            secret,
            notes,
            ct);
        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Radius));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteRadius(int id, CancellationToken ct)
    {
        if (!await TryLoadScopeAsync(ct))
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        NetworkAccessOperationResult result = await _access.DeleteRadiusEndpointAsync(
            (int)ViewBag.CompanyNetworkId, id, ct);
        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Radius));
    }

    private async Task<bool> TryLoadScopeAsync(CancellationToken ct)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user?.NetworkId is not int mainNetId)
        {
            TempData["Error"] = "لا تتوفر شبكة مرتبطة بالحساب.";
            return false;
        }

        List<int> childIds = await _context.Networks.AsNoTracking()
            .Where(n => n.ParentNetworkId == mainNetId)
            .Select(n => n.Id)
            .ToListAsync(ct);
        List<int> networkIds = [mainNetId, .. childIds];
        ViewBag.CompanyNetworkId = await _access.ResolveCompanyNetworkIdAsync(mainNetId, ct);
        ViewBag.Servers = await _access.ListServersAsync(networkIds, ct);
        return true;
    }

    private async Task<MikroTikServer?> ResolveServerAsync(int? serverId, CancellationToken ct)
    {
        IReadOnlyList<NetworkAccessServerOption> servers =
            ViewBag.Servers as IReadOnlyList<NetworkAccessServerOption> ?? [];
        int? selected = serverId ?? servers.FirstOrDefault()?.Id;
        ViewBag.SelectedServerId = selected;
        if (selected is not int id)
        {
            return null;
        }

        NetworkAccessServerOption? option = servers.FirstOrDefault(s => s.Id == id);
        if (option == null)
        {
            return null;
        }

        return await _context.MikroTikServers.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == option.Id, ct);
    }

    private async Task LoadLivePoolsAsync(int? serverId, CancellationToken ct)
    {
        ViewBag.LivePools = MikroTikLiveReadResultEmpty();
        MikroTikServer? server = await ResolveServerAsync(serverId, ct);
        if (server != null)
        {
            ViewBag.LivePools = await _access.ReadAddressPoolsAsync(server, ct);
        }
    }

    private static MikroTikLiveReadResult MikroTikLiveReadResultEmpty() =>
        new(true, null, []);
}
