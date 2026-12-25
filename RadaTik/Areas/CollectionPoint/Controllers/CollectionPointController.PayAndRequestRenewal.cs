using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Domain.CollectionPoint;
using global::RadaTik.Services.CollectionPoint;
using global::RadaTik.Services.Clients;
using global::RadaTik.ViewModels.CollectionPoint;

namespace RadaTik.Areas.CollectionPoint.Controllers
{

    public partial class CollectionPointController
    {

        /// <summary>تسديد وتجديد اشتراك مباشر من صفحة التفاصيل</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PayAndRequestRenewal(int clientId, decimal amount, string? notes)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = await GetNetworkIdForCollectionPointAsync(user);
            if (user == null || !networkId.HasValue)
            {
                TempData["Error"] = "هذه العملية تتطلب اختيار شبكة من لوحة نقطة التحصيل أولاً.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                CollectionPointOperationOutcome outcome = await _renewalOrchestrator.PayAndRenewAsync(
                    new PayAndRenewCommand(clientId, networkId.Value, user.Id, notes));
                return ApplyOperationOutcome(outcome);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في تسديد وتقديم طلب تجديد للعميل {ClientId}", clientId);
                TempData["Error"] = "حدث خطأ أثناء تنفيذ العملية.";
                return RedirectToAction(nameof(ClientDetails), new { id = clientId });
            }
        }

        [HttpGet]
        public async Task<IActionResult> ReceivePayment(int id)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = await GetNetworkIdForCollectionPointAsync(user);

            if (user == null || !networkId.HasValue)
            {
                TempData["Error"] = "هذه العملية تتطلب اختيار شبكة من لوحة نقطة التحصيل أولاً.";
                return RedirectToAction(nameof(Index));
            }

            Client? client = await _context.Clients.FirstOrDefaultAsync(c => c.Id == id && c.NetworkId == networkId.Value);
            if (client == null)
            {
                return NotFound();
            }

            CompanyFinancialSnapshot financial = await _companyFinancial.GetSnapshotAsync(
                client.NetworkId ?? networkId.Value);

            bool requiresExchange = CurrencyHelper.RequiresExchangeAtCollection(client.AccountCurrency);
            return View(new ReceivePaymentViewModel
            {
                ClientId = client.Id,
                ClientName = client.Name,
                ClientUserName = client.UserName,
                CurrentClientBalance = client.Balance,
                AccountCurrency = client.AccountCurrency,
                RequiresExchange = requiresExchange,
                ExchangeRate = financial.DefaultUsdToSypExchangeRate
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReceivePayment(ReceivePaymentViewModel model)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = await GetNetworkIdForCollectionPointAsync(user);

            if (user == null || !networkId.HasValue)
            {
                TempData["Error"] = "هذه العملية تتطلب اختيار شبكة من لوحة نقطة التحصيل أولاً.";
                return RedirectToAction(nameof(Index));
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                ReceivePaymentOutcome outcome = await _receivePaymentService.ProcessAsync(
                    new ReceivePaymentCommand(
                        model.ClientId,
                        model.Amount,
                        model.ExchangeRate,
                        model.Notes,
                        user.Id,
                        networkId.Value));

                if (outcome.NotFound)
                {
                    return NotFound();
                }

                if (outcome.ReturnView && outcome.ViewModel != null)
                {
                    if (!string.IsNullOrEmpty(outcome.ErrorMessage))
                    {
                        ModelState.AddModelError(string.Empty, outcome.ErrorMessage);
                    }

                    return View(outcome.ViewModel);
                }

                if (!outcome.IsSuccess)
                {
                    ModelState.AddModelError(string.Empty, outcome.ErrorMessage ?? "تعذر تسجيل التحصيل.");
                    return View(model);
                }

                TempData["Success"] = outcome.SuccessMessage;
                return RedirectToAction(nameof(Index), new { q = outcome.RedirectSearchQuery });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ أثناء تسجيل التحصيل للعميل {ClientId}", model.ClientId);
                ModelState.AddModelError(string.Empty, "حدث خطأ أثناء تسجيل التحصيل.");
                return View(model);
            }
        }

        public async Task<IActionResult> History(DateTime? from = null, DateTime? to = null)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            // Ignore network query filters: history rows may reference clients outside the
            // point's current network scope, and required Client includes then fail materialization.
            IQueryable<PaymentTransaction> query = _context.PaymentTransactions
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(t => t.ReceivedByUserId == user.Id)
                .Include(t => t.Client)
                .Include(t => t.ReceivedByUser);

            DateTime? fromDate = from?.Date;
            DateTime? toDate = to?.Date;
            if (fromDate.HasValue)
            {
                query = query.Where(t => t.PaymentDate >= fromDate.Value);
            }

            if (toDate.HasValue)
            {
                DateTime toExclusive = toDate.Value.AddDays(1);
                query = query.Where(t => t.PaymentDate < toExclusive);
            }

            bool hasDateFilter = fromDate.HasValue || toDate.HasValue;
            List<PaymentTransaction> txs = hasDateFilter
                ? await query.OrderByDescending(t => t.PaymentDate).Take(2000).ToListAsync()
                : await query.OrderByDescending(t => t.PaymentDate).Take(200).ToListAsync();

            List<CollectionPointHistoryPrintRow> printRows = [];
            decimal totalWithTax = 0m;
            int sequence = 1;
            foreach (PaymentTransaction t in txs)
            {
                decimal paid = t.PaymentAmount > 0 ? t.PaymentAmount : t.Amount;
                totalWithTax += paid;
                printRows.Add(new CollectionPointHistoryPrintRow
                {
                    Sequence = sequence++,
                    FullName = t.Client?.Name ?? $"عميل رقم {t.ClientId}",
                    PhoneNumber = string.IsNullOrWhiteSpace(t.Client?.PhoneNumber) ? "—" : t.Client!.PhoneNumber!,
                    ProfileSpeed = string.IsNullOrWhiteSpace(t.Client?.ProfileName) ? "—" : t.Client!.ProfileName!,
                    AmountPaid = paid,
                    PaymentDate = t.PaymentDate
                });
            }

            CollectionPointHistoryViewModel model = new()
            {
                CollectionPointName = user.FullName ?? user.UserName ?? "نقطة التحصيل",
                PrintedAt = DateTime.Now,
                From = fromDate,
                To = toDate,
                TotalWithTax = totalWithTax,
                TotalWithoutTax = totalWithTax,
                TaxAmount = 0m,
                ResultCount = txs.Count,
                Transactions = txs,
                PrintRows = printRows
            };

            return View(model);
        }

        /// <summary>تصدير PDF لعمليات التحصيل الخاصة بشركة واحدة (طباعة / حفظ PDF).</summary>
        [HttpGet]
        public async Task<IActionResult> ExportCompanyPdf(
            int id,
            DateTime? from = null,
            DateTime? to = null,
            string? range = null,
            string? op = null)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            int networkId = id;
            if (networkId <= 0)
            {
                TempData["Error"] = "الشركة غير محددة.";
                return RedirectToAction(nameof(Index));
            }

            CollectionPointAccessScope access = await CollectionPointNetworkAccess.ResolveAsync(_context, user);
            if (!access.CanAccess(networkId))
            {
                TempData["Error"] = "هذه الشركة غير متاحة لنقطة التحصيل.";
                return RedirectToAction(nameof(Index));
            }

            Network? company = await _context.Networks
                .AsNoTracking()
                .Include(n => n.ManagerUser)
                .Include(n => n.ParentNetwork)
                .FirstOrDefaultAsync(n => n.Id == networkId);
            if (company == null)
            {
                TempData["Error"] = "الشركة غير موجودة.";
                return RedirectToAction(nameof(Index));
            }

            DateTime today = DateTime.Now.Date;
            string rangeKey = string.IsNullOrWhiteSpace(range) ? "custom" : range.Trim().ToLowerInvariant();
            DateTime? fromDate;
            DateTime? toDate;
            switch (rangeKey)
            {
                case "month":
                    fromDate = new DateTime(today.Year, today.Month, 1);
                    toDate = today;
                    break;
                case "today":
                    fromDate = today;
                    toDate = today;
                    break;
                case "last7":
                    fromDate = today.AddDays(-6);
                    toDate = today;
                    break;
                case "last30":
                    fromDate = today.AddDays(-29);
                    toDate = today;
                    break;
                case "all":
                    fromDate = null;
                    toDate = null;
                    break;
                default:
                    rangeKey = "custom";
                    fromDate = from?.Date;
                    toDate = to?.Date;
                    break;
            }

            if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
            {
                (fromDate, toDate) = (toDate, fromDate);
            }

            string selectedOp = string.IsNullOrWhiteSpace(op) ? "" : op.Trim();
            HashSet<string> allowedOps = new(StringComparer.OrdinalIgnoreCase)
            {
                "Renewal", "ReceivePayment", "ClientTopUp"
            };
            if (!string.IsNullOrEmpty(selectedOp) && !allowedOps.Contains(selectedOp))
            {
                selectedOp = "";
            }

            IQueryable<PaymentTransaction> query = _context.PaymentTransactions
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(t => t.ReceivedByUserId == user.Id)
                .Where(t => t.NetworkId == networkId
                    || (t.Client != null && t.Client.NetworkId == networkId))
                .Include(t => t.Client);

            if (fromDate.HasValue)
            {
                query = query.Where(t => t.PaymentDate >= fromDate.Value);
            }

            if (toDate.HasValue)
            {
                DateTime toExclusive = toDate.Value.AddDays(1);
                query = query.Where(t => t.PaymentDate < toExclusive);
            }

            if (!string.IsNullOrEmpty(selectedOp))
            {
                string opFilter = selectedOp;
                query = query.Where(t => t.OperationType == opFilter);
            }

            List<PaymentTransaction> txs = await query
                .OrderByDescending(t => t.PaymentDate)
                .Take(5000)
                .ToListAsync();

            List<int> paymentIds = txs.Select(t => t.Id).ToList();
            Dictionary<int, decimal> commissionByPayment = new();
            if (paymentIds.Count > 0)
            {
                // 1) سجل المحفظة إن وُجد
                Dictionary<int, decimal> fromWallet = await _context.NetworkWalletTransactions
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(w => w.Type == NetworkWalletTransactionType.CollectionCommission
                        && w.RelatedPaymentTransactionId != null
                        && paymentIds.Contains(w.RelatedPaymentTransactionId.Value))
                    .GroupBy(w => w.RelatedPaymentTransactionId!.Value)
                    .Select(g => new { PaymentId = g.Key, Fee = g.Sum(x => x.SignedAmount < 0 ? -x.SignedAmount : x.SignedAmount) })
                    .ToDictionaryAsync(x => x.PaymentId, x => x.Fee);

                foreach (KeyValuePair<int, decimal> kv in fromWallet)
                {
                    commissionByPayment[kv.Key] = kv.Value;
                }

                // 2) القيود المحاسبية (لا تُمس عند تصفير المحفظة)
                List<int> missingIds = paymentIds
                    .Where(id => !commissionByPayment.ContainsKey(id) || commissionByPayment[id] <= 0m)
                    .ToList();
                if (missingIds.Count > 0)
                {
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
                }
            }

            List<CollectionPointCompanyPdfRow> rows = [];
            decimal totalAmount = 0m;
            decimal totalCommission = 0m;
            decimal grandTotal = 0m;
            int sequence = 1;
            HashSet<int> distinctClients = new();

            foreach (PaymentTransaction t in txs)
            {
                decimal total = t.PaymentAmount > 0 ? t.PaymentAmount : t.Amount;
                // الأولوية: العمولة المحفوظة على العملية نفسها (ثابتة تاريخياً)
                decimal commission = t.CommissionAmount;
                if (commission <= 0m && commissionByPayment.TryGetValue(t.Id, out decimal linkedFee))
                {
                    commission = linkedFee;
                }

                if (commission < 0m)
                {
                    commission = -commission;
                }

                decimal amount = total - commission;
                if (amount < 0m)
                {
                    amount = 0m;
                }

                totalAmount += amount;
                totalCommission += commission;
                grandTotal += total;
                distinctClients.Add(t.ClientId);

                rows.Add(new CollectionPointCompanyPdfRow
                {
                    Sequence = sequence++,
                    FullName = string.IsNullOrWhiteSpace(t.Client?.Name) ? $"عميل رقم {t.ClientId}" : t.Client!.Name!,
                    PhoneNumber = string.IsNullOrWhiteSpace(t.Client?.PhoneNumber) ? "—" : t.Client!.PhoneNumber!,
                    AccountUserName = string.IsNullOrWhiteSpace(t.Client?.UserName) ? "—" : t.Client!.UserName!,
                    Amount = amount,
                    Commission = commission,
                    Total = total,
                    PaymentDate = t.PaymentDate
                });
            }

            string? companyLogo = company.LogoPath ?? company.ParentNetwork?.LogoPath;
            string? companyPhone = company.ManagerUser?.PhoneNumber ?? company.ManagerUser?.UserName;

            CollectionPointCompanyPdfExportViewModel model = new()
            {
                SiteName = "RADATIK",
                SiteLogoUrl = Url.Content("~/images/brand/logo-horizontal-light.svg"),
                CompanyName = company.Name,
                CompanyLogoUrl = string.IsNullOrWhiteSpace(companyLogo) ? null : Url.Content(companyLogo),
                CompanyPhone = companyPhone,
                CollectionPointName = user.FullName ?? user.UserName ?? "نقطة التحصيل",
                PrintedAt = DateTime.Now,
                From = fromDate,
                To = toDate,
                NetworkId = networkId,
                SubscriberCount = distinctClients.Count,
                OperationCount = rows.Count,
                TotalAmount = totalAmount,
                TotalCommission = totalCommission,
                GrandTotal = grandTotal,
                RangeKey = rangeKey,
                SelectedOperationType = selectedOp,
                Rows = rows
            };

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> UnreadNotificationsCount()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Json(new { count = 0 });
            }

            int count = await _context.UserNotifications
                .AsNoTracking()
                .CountAsync(n => n.UserId == user.Id && !n.IsRead);

            return Json(new { count });
        }
    }
}
