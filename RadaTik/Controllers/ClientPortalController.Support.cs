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
        #region الشكاوى

        public async Task<IActionResult> Complaints()
        {
            ViewData["Title"] = "الشكاوى";
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            CompanyClientPresenceSnapshot presence = await _clientPresence.GetForCurrentClientAsync(User);
            if (!presence.HasComplaintContacts)
            {
                TempData["Error"] = "لم تحدد الشركة أرقام شكاوى ظاهرة حالياً.";
                return RedirectToAction(nameof(Index));
            }

            return View(presence);
        }

        /// <summary>دردشة خدمة العملاء داخل بوابة المشترك (نفس صندوق الشركة + موظف AI).</summary>
        [HttpGet]
        public async Task<IActionResult> SupportChat(CancellationToken ct)
        {
            ViewData["Title"] = "الدعم المباشر";
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Challenge();
            }

            CustomerServiceActionResult result = await _customerService.GetOrStartClientPortalConversationAsync(
                client.Id, user.Id, ct);
            if (!result.Ok || result.Detail == null)
            {
                TempData["Error"] = result.Message;
                return RedirectToAction(nameof(Index));
            }

            return View(result.Detail);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SupportChat(int conversationId, string body, CancellationToken ct)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Challenge();
            }

            CustomerServiceActionResult result = await _customerService.PostClientPortalMessageAsync(
                client.Id, conversationId, user.Id, body, ct);
            TempData[result.Ok ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(SupportChat));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SupportChatAssist(int conversationId, string assistAction, CancellationToken ct)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Challenge();
            }

            CustomerServiceActionResult result = await _customerService.ApplyClientPortalAssistActionAsync(
                client.Id, conversationId, user.Id, assistAction, ct);
            TempData[result.Ok ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(SupportChat));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SupportChatNew(CancellationToken ct)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                return RedirectToAction("Index", "Home");
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Challenge();
            }

            // أغلق المحادثة الداخلية المفتوحة ثم افتح جديدة
            CustomerServiceConversation? open = await _context.CustomerServiceConversations
                .Where(c => c.ClientId == client.Id
                            && c.Channel == CustomerServiceChannel.Internal
                            && c.Status != CustomerServiceConversationStatus.Closed)
                .OrderByDescending(c => c.UpdatedAtUtc)
                .FirstOrDefaultAsync(ct);
            if (open != null)
            {
                await _customerService.CloseConversationAsync(open.NetworkId, open.Id, user.Id, ct);
            }

            await _customerService.GetOrStartClientPortalConversationAsync(client.Id, user.Id, ct);
            TempData["Success"] = "تم بدء محادثة جديدة.";
            return RedirectToAction(nameof(SupportChat));
        }

        #endregion
    }
}
