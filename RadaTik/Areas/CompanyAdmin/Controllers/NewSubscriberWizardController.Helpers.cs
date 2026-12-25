using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.Clients;
using global::RadaTik.Services.NewSubscriberWizard;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class NewSubscriberWizardController
{

    [HttpGet]
    public async Task<IActionResult> GetSectorsByServer(int? serverId)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(Array.Empty<object>());
        }

        IQueryable<Sector> query = SharedSectorQuery(networkId.Value, serverId);

        List<WizardSectorOptionJson> sectors = await query
            .OrderBy(s => s.Name)
            .Select(s => new WizardSectorOptionJson(s.Id, s.Name))
            .ToListAsync();

        return Json(sectors);
    }

    [HttpGet]
    public async Task<IActionResult> GetProfilesByServer(int serverId)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(Array.Empty<object>());
        }

        IReadOnlyList<ClientFormProfileOption> profiles =
            await _formLookup.GetProfilesByServerAsync(serverId, networkId.Value);

        return Json(profiles.Select(p => new WizardProfileOptionJson(p.Id, p.Name)));
    }

    private string GetReceiverArea()
    {
        if (User.IsInRole(RoleNames.CompanyEmployee) || User.IsInRole(RoleNames.EmployeeLegacy))
        {
            return "CompanyEmployee";
        }

        return "CompanyAdmin";
    }

    private async Task<NewSubscriberWizardPath> InferWizardPathAsync(Client client, int networkId)
    {
        if (!client.ReceiverId.HasValue)
        {
            return NewSubscriberWizardPath.TowerDirect;
        }

        bool hasPeers = await _context.Clients
            .AsNoTracking()
            .AnyAsync(c => c.ReceiverId == client.ReceiverId && c.Id != client.Id && c.NetworkId == networkId);

        return hasPeers
            ? NewSubscriberWizardPath.SharedSelectReceiver
            : NewSubscriberWizardPath.ExistingReceiverFromList;
    }

    private static string GetPathLabel(NewSubscriberWizardPath path) => path switch
    {
        NewSubscriberWizardPath.TowerDirect => "من البرج مباشرة (بدون لاقط)",
        NewSubscriberWizardPath.PrivateNewReceiver => "لاقط خاص (جديد)",
        NewSubscriberWizardPath.SharedSelectReceiver => "لاقط مشترك",
        NewSubscriberWizardPath.ExistingReceiverFromList => "لاقط من القائمة",
        _ => "—"
    };

    private async Task<List<ReceiverPickOption>> LoadReceiverOptionsAsync(int networkId)
    {
        var receivers = await _context.Receivers
            .AsNoTracking()
            .Where(r => r.NetworkId == networkId && r.IsActive)
            .OrderBy(r => r.Name)
            .Select(r => new
            {
                r.Id,
                Name = r.Name ?? $"#{r.Id}",
                SectorName = r.Sector.Name ?? "—",
                ServerName = r.Sector.MikroTikServer != null ? r.Sector.MikroTikServer.Name! : "—",
                SubscriberCount = r.Clients.Count
            })
            .ToListAsync();

        return receivers.Select(r => new ReceiverPickOption
        {
            Id = r.Id,
            Name = r.Name,
            SectorName = r.SectorName,
            ServerName = r.ServerName,
            IsShared = r.SubscriberCount > 1
        }).ToList();
    }

    private IQueryable<Sector> SharedSectorQuery(int networkId, int? serverId)
    {
        IQueryable<Sector> query = _context.Sectors
            .AsNoTracking()
            .Where(s => s.IsActive)
            .Where(s => s.NetworkId == networkId || (s.MikroTikServer != null && s.MikroTikServer.NetworkId == networkId));

        if (serverId is > 0)
        {
            query = query.Where(s => s.MikroTikServerId == serverId.Value);
        }

        return query;
    }

    private IQueryable<Receiver> SharedReceiverQuery(int networkId, int? serverId, int? sectorId)
    {
        IQueryable<Receiver> query = _context.Receivers
            .AsNoTracking()
            .Where(r =>
                r.NetworkId == networkId
                || r.Sector.NetworkId == networkId
                || (r.Sector.MikroTikServer != null && r.Sector.MikroTikServer.NetworkId == networkId));

        if (serverId is > 0)
        {
            query = query.Where(r => r.Sector.MikroTikServerId == serverId.Value);
        }

        if (sectorId is > 0)
        {
            query = query.Where(r => r.SectorId == sectorId.Value);
        }

        return query;
    }

    private async Task<NewSubscriberWizardSharedReceiverViewModel> BuildSharedReceiverViewModelAsync(
        int networkId,
        int? serverId,
        int? sectorId)
    {
        List<SelectListItem> servers = await _context.MikroTikServers
            .AsNoTracking()
            .Where(s => s.NetworkId == networkId && s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new SelectListItem(s.Name, s.Id.ToString()))
            .ToListAsync();

        List<WizardSectorLookup> sectors = await SharedSectorQuery(networkId, null)
            .OrderBy(s => s.Name)
            .Select(s => new WizardSectorLookup
            {
                Id = s.Id,
                Name = s.Name ?? ("#" + s.Id),
                MikroTikServerId = s.MikroTikServerId
            })
            .ToListAsync();

        List<ReceiverPickOption> receivers = await SharedReceiverQuery(networkId, null, null)
            .OrderBy(r => r.Name)
            .Select(r => new ReceiverPickOption
            {
                Id = r.Id,
                Name = r.Name ?? $"#{r.Id}",
                SectorName = r.Sector.Name ?? "—",
                ServerName = r.Sector.MikroTikServer != null ? r.Sector.MikroTikServer.Name! : "—",
                MikroTikServerId = r.Sector.MikroTikServerId,
                SectorId = r.SectorId,
                IsShared = true,
                IsActive = r.IsActive
            })
            .ToListAsync();

        return new NewSubscriberWizardSharedReceiverViewModel
        {
            MikroTikServerId = serverId,
            SectorId = sectorId,
            Servers = servers,
            Sectors = sectors,
            Receivers = receivers
        };
    }

    private async Task LoadSubscriberViewDataAsync(
        int networkId,
        NewSubscriberWizardState state,
        int? selectedServerId)
    {
        int? serverId = selectedServerId ?? state.MikroTikServerId;
        IReadOnlyList<ClientFormProfileOption> profiles = serverId.HasValue
            ? await _formLookup.GetProfilesByServerAsync(serverId.Value, networkId)
            : Array.Empty<ClientFormProfileOption>();

        ViewBag.Profiles = new SelectList(profiles, nameof(ClientFormProfileOption.Id), nameof(ClientFormProfileOption.Name));
        ViewBag.ProfileSelectEnabled = serverId.HasValue;
        ViewBag.WizardPathLabel = GetPathLabel(state.Path);
        ViewBag.RequireMikroTikServer = state.Path == NewSubscriberWizardPath.TowerDirect;
        ViewBag.LockMikroTikServer = state.Path != NewSubscriberWizardPath.TowerDirect && state.MikroTikServerId.HasValue;
        ViewBag.SelectedSectorName = null;
        ViewBag.SelectedReceiverName = null;
        ViewBag.CanEditVipBenefits = !IsEmployeeArea;
        Network? selectedNetwork = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId);
        int companyId = selectedNetwork?.ParentNetworkId ?? networkId;
        ViewBag.CompanyVipDefaultPercent = await _context.Networks.AsNoTracking()
            .Where(n => n.Id == companyId)
            .Select(n => n.VipDiscountPercent)
            .FirstOrDefaultAsync();

        if (state.ReceiverId is > 0)
        {
            var linkMeta = await _context.Receivers
                .AsNoTracking()
                .Where(r => r.Id == state.ReceiverId.Value && r.NetworkId == networkId)
                .Select(r => new { ReceiverName = r.Name, SectorName = r.Sector.Name })
                .FirstOrDefaultAsync();
            if (linkMeta != null)
            {
                ViewBag.SelectedReceiverName = linkMeta.ReceiverName;
                ViewBag.SelectedSectorName = linkMeta.SectorName;
            }
        }

        if (state.Path != NewSubscriberWizardPath.TowerDirect && state.MikroTikServerId.HasValue)
        {
            ViewBag.MikroTikServers = new SelectList(
                await _context.MikroTikServers.AsNoTracking()
                    .Where(s => s.Id == state.MikroTikServerId)
                    .Select(s => new { s.Id, s.Name })
                    .ToListAsync(),
                "Id",
                "Name",
                state.MikroTikServerId);
            return;
        }

        ViewBag.MikroTikServers = new SelectList(
            await _context.MikroTikServers.AsNoTracking()
                .Where(s => s.NetworkId == networkId && s.IsActive)
                .OrderBy(s => s.Name)
                .Select(s => new { s.Id, s.Name })
                .ToListAsync(),
            "Id",
            "Name",
            serverId);
    }
}
