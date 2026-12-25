using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.ViewModels.CollectionPoints;

namespace RadaTik.Areas.CompanyAdmin.Controllers
{

    public partial class CollectionPointsController
    {

        // POST: CollectionPoints/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("CollectionPointAccounts.Manage")]
        public async Task<IActionResult> Edit(int id, EditCollectionPointViewModel model)
        {
            if (id != model.Id)
            {
                return NotFound();
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

            if (currentUser == null || !networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction(nameof(Accounts));
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            if (model.NewBalance < 0)
            {
                ModelState.AddModelError(nameof(model.NewBalance), "لا يُسمح بإدخال رصيد سالب.");
                return View(model);
            }

            try
            {
                CollectionPointAccount? account = await _context.CollectionPointAccounts
                    .Include(a => a.User)
                    .FirstOrDefaultAsync(a => a.Id == id && a.NetworkId == networkId.Value);

                if (account == null)
                {
                    return NotFound();
                }

                account.Balance = model.NewBalance;
                account.UpdatedAt = DateTime.Now;

                _context.Update(account);
                await _context.SaveChangesAsync();

                TempData["Success"] = $"تم تحديث رصيد نقطة التحصيل: {account.User?.UserName}";
                return RedirectToAction(nameof(Accounts));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في تعديل رصيد نقطة تحصيل {AccountId}", id);
                ModelState.AddModelError(string.Empty, $"حدث خطأ أثناء حفظ التعديلات: {ex.Message}");
                return View(model);
            }
        }

        // GET: CollectionPoints/Details/5 - تفاصيل عمليات التحصيل لنقطة تحصيل (مشتركو الشركة فقط)
        [RequirePermission("CollectionPointAccounts.View")]
        public async Task<IActionResult> Details(int id, DateTime? from = null, DateTime? to = null)
        {
            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

            if (currentUser == null || !networkId.HasValue)
            {
                TempData["Error"] = "يرىجى تحديد شبكة أولاً";
                return RedirectToAction(nameof(Index));
            }

            // الحساب قد يكون لنقطة مستقلة؛ نعتمد عزل الشركة على معاملات NetworkId للمشتركين.
            CollectionPointAccount? account = await _context.CollectionPointAccounts
                .Include(a => a.User)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (account == null)
            {
                return NotFound();
            }

            bool hasCompanyPayments = await _context.PaymentTransactions
                .AsNoTracking()
                .AnyAsync(t => t.ReceivedByUserId == account.UserId
                               && t.NetworkId == networkId.Value
                               && t.Client != null
                               && t.Client.NetworkId == networkId.Value);
            if (!hasCompanyPayments && account.NetworkId != networkId.Value)
            {
                return NotFound();
            }

            DateTime? fromDt = from?.Date;
            DateTime? toExclusive = to?.Date.AddDays(1);
            if (fromDt.HasValue && to.HasValue && to.Value.Date < fromDt.Value)
            {
                (fromDt, toExclusive) = (to.Value.Date, fromDt.Value.AddDays(1));
                (from, to) = (to.Value.Date, from.Value.Date);
            }

            IQueryable<PaymentTransaction> query = _context.PaymentTransactions
                .AsNoTracking()
                .Include(t => t.Client!)
                    .ThenInclude(c => c.Profile)
                .Where(t => t.ReceivedByUserId == account.UserId
                            && t.NetworkId == networkId.Value
                            && t.Client != null
                            && t.Client.NetworkId == networkId.Value);

            if (fromDt.HasValue)
            {
                query = query.Where(t => t.PaymentDate >= fromDt.Value);
            }

            if (toExclusive.HasValue)
            {
                query = query.Where(t => t.PaymentDate < toExclusive.Value);
            }

            bool hasDateFilter = fromDt.HasValue || toExclusive.HasValue;
            List<PaymentTransaction> transactions = hasDateFilter
                ? await query.OrderByDescending(t => t.PaymentDate).Take(5000).ToListAsync()
                : await query.OrderByDescending(t => t.PaymentDate).Take(500).ToListAsync();

            Dictionary<int, decimal> linkedCommission = await LoadLinkedCommissionByPaymentAsync(
                transactions.Select(t => t.Id).ToList());

            List<CollectionPointDetailsPrintRow> printRows = new();
            decimal totalAmount = 0m;
            decimal totalCommission = 0m;
            decimal grandTotal = 0m;
            int sequence = 1;

            foreach (PaymentTransaction t in transactions)
            {
                decimal total = t.PaymentAmount > 0 ? t.PaymentAmount : t.Amount;
                decimal commission = ResolvePaymentCommission(t, linkedCommission);
                decimal amount = total - commission;
                if (amount < 0m)
                {
                    amount = 0m;
                }

                totalAmount += amount;
                totalCommission += commission;
                grandTotal += total;

                printRows.Add(new CollectionPointDetailsPrintRow
                {
                    Sequence = sequence++,
                    FullName = t.Client?.Name ?? $"عميل رقم {t.ClientId}",
                    PhoneNumber = string.IsNullOrWhiteSpace(t.Client?.PhoneNumber) ? "—" : t.Client!.PhoneNumber!,
                    ProfileSpeed = BuildProfileSpeed(t.Client),
                    OperationTypeLabel = OperationTypeLabel(t.OperationType),
                    Amount = amount,
                    Commission = commission,
                    Total = total,
                    PaymentDate = t.PaymentDate
                });
            }

            CollectionPointDetailsViewModel model = new CollectionPointDetailsViewModel
            {
                AccountId = account.Id,
                UserId = account.UserId,
                UserName = account.User?.FullName
                    ?? account.User?.UserName
                    ?? account.UserId,
                CurrentBalance = account.Balance,
                From = from?.Date,
                To = to?.Date,
                PrintedAt = DateTime.Now,
                TotalAmount = totalAmount,
                TotalCommission = totalCommission,
                GrandTotal = grandTotal,
                ResultCount = transactions.Count,
                Transactions = transactions,
                PrintRows = printRows
            };

            ViewBag.CanManage = await _permissionService.HasPermissionAsync(User, "CollectionPointAccounts.Manage");
            return View(model);
        }

        /// <summary>
        /// طلبات تغذية رصيد نقاط التحصيل تُعالَج حصرياً من مدير النظام.
        /// </summary>
        [RequirePermission("CollectionPointAccounts.Manage")]
        public IActionResult TopUpRequests(CollectionPointTopUpStatus? status = null)
        {
            TempData["Info"] = "طلبات تغذية رصيد نقاط التحصيل تُقدَّم وتُراجع حصرياً من قبل مدير النظام.";
            return RedirectToAction(nameof(Accounts));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("CollectionPointAccounts.Manage")]
        public IActionResult ApproveTopUpRequest(int id, string? adminNotes = null)
        {
            TempData["Error"] = "لا يمكن معالجة طلبات تغذية نقاط التحصيل من لوحة مدير الشركة؛ يتم ذلك من لوحة مدير النظام فقط.";
            return RedirectToAction(nameof(Accounts));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("CollectionPointAccounts.Manage")]
        public IActionResult RejectTopUpRequest(int id, string? adminNotes = null)
        {
            TempData["Error"] = "لا يمكن معالجة طلبات تغذية نقاط التحصيل من لوحة مدير الشركة؛ يتم ذلك من لوحة مدير النظام فقط.";
            return RedirectToAction(nameof(Accounts));
        }

        private static string OperationTypeLabel(string? operationType) =>
            operationType switch
            {
                "Renewal" => "تجديد",
                "ClientTopUp" => "تغذية رصيد",
                _ => "تحصيل"
            };

        /// <summary>
        /// عمولة التحصيل المحفوظة على العملية، مع fallback لسجل المحفظة ثم القيود المحاسبية.
        /// </summary>
        private static decimal ResolvePaymentCommission(
            PaymentTransaction payment,
            IReadOnlyDictionary<int, decimal> linkedCommission)
        {
            decimal commission = payment.CommissionAmount;
            if (commission <= 0m && linkedCommission.TryGetValue(payment.Id, out decimal linkedFee))
            {
                commission = linkedFee;
            }

            if (commission < 0m)
            {
                commission = -commission;
            }

            return commission;
        }

        private async Task<Dictionary<int, decimal>> LoadLinkedCommissionByPaymentAsync(List<int> paymentIds)
        {
            Dictionary<int, decimal> commissionByPayment = new();
            if (paymentIds.Count == 0)
            {
                return commissionByPayment;
            }

            Dictionary<int, decimal> fromWallet = await _context.NetworkWalletTransactions
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(w => w.Type == NetworkWalletTransactionType.CollectionCommission
                    && w.RelatedPaymentTransactionId != null
                    && paymentIds.Contains(w.RelatedPaymentTransactionId.Value))
                .GroupBy(w => w.RelatedPaymentTransactionId!.Value)
                .Select(g => new
                {
                    PaymentId = g.Key,
                    Fee = g.Sum(x => x.SignedAmount < 0 ? -x.SignedAmount : x.SignedAmount)
                })
                .ToDictionaryAsync(x => x.PaymentId, x => x.Fee);

            foreach (KeyValuePair<int, decimal> kv in fromWallet)
            {
                commissionByPayment[kv.Key] = kv.Value;
            }

            List<int> missingIds = paymentIds
                .Where(id => !commissionByPayment.ContainsKey(id) || commissionByPayment[id] <= 0m)
                .ToList();
            if (missingIds.Count == 0)
            {
                return commissionByPayment;
            }

            Dictionary<int, decimal> fromJournal = await _context.JournalEntries
                .AsNoTracking()
                .Where(j => j.SourceType == Models.Business.JournalSourceType.CollectionCommission
                    && j.SourceId != null
                    && missingIds.Contains(j.SourceId.Value))
                .Select(j => new
                {
                    PaymentId = j.SourceId!.Value,
                    Fee = j.Lines.Where(l => l.Debit > 0m).Sum(l => l.Debit)
                })
                .GroupBy(x => x.PaymentId)
                .Select(g => new { PaymentId = g.Key, Fee = g.Sum(x => x.Fee) })
                .ToDictionaryAsync(x => x.PaymentId, x => x.Fee);

            foreach (KeyValuePair<int, decimal> kv in fromJournal)
            {
                if (kv.Value > 0m)
                {
                    commissionByPayment[kv.Key] = kv.Value;
                }
            }

            return commissionByPayment;
        }

        private static string BuildProfileSpeed(Client? client)
        {
            string profileName = client?.Profile?.Name ?? client?.ProfileName ?? "";
            string speed = client?.Profile?.DownloadSpeedDisplay ?? "";
            if (string.IsNullOrWhiteSpace(profileName) && string.IsNullOrWhiteSpace(speed))
            {
                return "—";
            }

            if (string.IsNullOrWhiteSpace(speed))
            {
                return profileName;
            }

            return string.IsNullOrWhiteSpace(profileName) ? speed : $"{profileName} ({speed})";
        }
    }
}
