using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Domain.FaultDiagnosis;
using RadaTik.Domain.Common;
using RadaTik.Services.ClientPortal;
using RadaTik.Services.Clients;
using RadaTik.Services.Company;
using RadaTik.Services.CustomerService;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PriceOffers;
using RadaTik.Services.Traffic;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Controllers
{

    public partial class ClientPortalController
    {

        /// <summary>
        /// مقارنة الباقات
        /// </summary>
        [AllowAnonymous]
        public async Task<IActionResult> ComparePlans(int[]? ids)
        {
            Client? currentClient = null;
            if (User.Identity?.IsAuthenticated == true)
            {
                currentClient = await GetCurrentClientAsync();
            }

            IQueryable<Profile> profilesQuery = _context.Profiles
                .Where(p => p.IsActive && p.IsVisibleToSubscriber);

            if (currentClient != null)
            {
                if (!currentClient.MikroTikServerId.HasValue)
                {
                    ViewBag.CurrentClient = currentClient;
                    ViewBag.CurrentProfileId = currentClient.ProfileId;
                    return View(new List<Profile>());
                }

                int serverId = currentClient.MikroTikServerId.Value;
                profilesQuery = profilesQuery.Where(p => p.MikroTikServerId == serverId);

                if (currentClient.NetworkId.HasValue)
                {
                    int networkId = currentClient.NetworkId.Value;
                    profilesQuery = profilesQuery.Where(p =>
                        p.NetworkId == null || p.NetworkId == networkId);
                }
            }
            else
            {
                profilesQuery = profilesQuery.Where(p => p.IsForNewClients);
            }

            List<Profile> profiles = await profilesQuery
                .OrderBy(p => p.DisplayOrder)
                .ThenBy(p => p.Price)
                .ToListAsync();

            // إذا تم تحديد باقات معينة للمقارنة
            if (ids != null && ids.Length > 0)
            {
                profiles = profiles.Where(p => ids.Contains(p.Id)).ToList();
            }

            ViewBag.CurrentClient = currentClient;
            ViewBag.CurrentProfileId = currentClient?.ProfileId;

            return View(profiles);
        }

        /// <summary>عرض/طباعة عقد الانضمام الموقّع إلكترونياً.</summary>
        [HttpGet]
        public async Task<IActionResult> MembershipContract(CancellationToken ct)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "تعذر العثور على بيانات حسابك.";
                return RedirectToAction(nameof(Index));
            }

            IClientMembershipContractAcceptanceService acceptanceSvc =
                HttpContext.RequestServices.GetRequiredService<IClientMembershipContractAcceptanceService>();
            ClientMembershipContractAcceptance? acceptance =
                await acceptanceSvc.GetAcceptanceAsync(client.Id, ct);

            if (acceptance == null)
            {
                return Redirect("/clientPortal/setup/membershipContract");
            }

            Client full = await _context.Clients.AsNoTracking()
                .Include(c => c.Network)
                .Include(c => c.Profile)
                .FirstAsync(c => c.Id == client.Id, ct);

            ViewBag.ContractDate = acceptance.AcceptedAtUtc;
            ViewBag.ContractTitle = acceptance.ContractTitle;
            ViewBag.ContractRecordNumber = "-";
            ViewBag.ContractLicenseNumber = "-";
            ViewBag.ContractBodyHtml = acceptance.ContractBodyHtmlSnapshot;
            ViewBag.ContractSignerFullName = acceptance.SignerFullName;
            ViewBag.ContractSignatureDataUrl = acceptance.SignatureDataUrl;
            ViewBag.ContractAcceptedAtUtc = acceptance.AcceptedAtUtc;
            ViewBag.ContractIsElectronicallySigned = true;

            return View("~/Areas/CompanyAdmin/Views/Clients/MembershipContract.cshtml", full);
        }
    }
}
