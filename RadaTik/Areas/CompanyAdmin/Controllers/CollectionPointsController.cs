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

    [Area("CompanyAdmin")]
    [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.SystemAdministrator},{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
    [Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.CollectionPoints)]
    public partial class CollectionPointsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IPermissionService _permissionService;
        private readonly ILogger<CollectionPointsController> _logger;

        public CollectionPointsController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            IPermissionService permissionService,
            ILogger<CollectionPointsController> logger)
        {
            _context = context;
            _userManager = userManager;
            _permissionService = permissionService;
            _logger = logger;
        }

        /// <summary>
        /// تقرير تسديدات مشتركي الشركة عبر نقاط التحصيل (الصفحة الرئيسية).
        /// </summary>
        [RequirePermission("CollectionPointAccounts.View")]
        public async Task<IActionResult> Index(DateTime? from = null, DateTime? to = null, string? collectionPointUserId = null)
        {
            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

            if (currentUser == null || !networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToRoute("networkManager-network");
            }

            // لا نحمل كل مستخدمي دور CollectionPoint إلى الذاكرة/SQL IN:
            // ذلك ينهار عند كثرة النقاط (حد 2100 باراميتر في SQL Server).
            string? collectionPointRoleId = await _context.Roles
                .AsNoTracking()
                .Where(r => r.Name == RoleNames.CollectionPoint)
                .Select(r => r.Id)
                .FirstOrDefaultAsync();

            IQueryable<string> collectionPointUserIdsQuery = string.IsNullOrEmpty(collectionPointRoleId)
                ? _context.CollectionPointAccounts.AsNoTracking().Select(a => a.UserId).Distinct()
                : _context.UserRoles.AsNoTracking()
                    .Where(ur => ur.RoleId == collectionPointRoleId)
                    .Select(ur => ur.UserId);

            DateTime? fromDt = from?.Date;
            DateTime? toExclusive = to?.Date.AddDays(1);
            if (fromDt.HasValue && to.HasValue && to.Value.Date < fromDt.Value)
            {
                (fromDt, toExclusive) = (to.Value.Date, fromDt.Value.AddDays(1));
                (from, to) = (to.Value.Date, from.Value.Date);
            }

            string? selectedPointUserId = string.IsNullOrWhiteSpace(collectionPointUserId)
                ? null
                : collectionPointUserId.Trim();

            // نقاط مرتبطة بهذه الشركة فقط (حسابات الشبكة + من سدّدوا لمشتركيها).
            List<string> companyPointUserIds = await _context.PaymentTransactions
                .AsNoTracking()
                .Where(t => t.NetworkId == networkId.Value
                            && t.Client != null
                            && t.Client.NetworkId == networkId.Value
                            && collectionPointUserIdsQuery.Contains(t.ReceivedByUserId))
                .Select(t => t.ReceivedByUserId)
                .Distinct()
                .ToListAsync();

            List<string> networkAccountUserIds = await _context.CollectionPointAccounts
                .AsNoTracking()
                .Where(a => a.NetworkId == networkId.Value)
                .Select(a => a.UserId)
                .Distinct()
                .ToListAsync();

            HashSet<string> companyPointUserIdSet = companyPointUserIds
                .Concat(networkAccountUserIds)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.Ordinal);

            if (selectedPointUserId != null && !companyPointUserIdSet.Contains(selectedPointUserId))
            {
                // اسمح بالتصفية إن كانت النقطة فعلاً ضمن دور التحصيل حتى لو بلا سجل سابق.
                bool isCollectionPoint = !string.IsNullOrEmpty(selectedPointUserId)
                    && await collectionPointUserIdsQuery.AnyAsync(id => id == selectedPointUserId);
                if (!isCollectionPoint)
                {
                    selectedPointUserId = null;
                }
            }

            IQueryable<PaymentTransaction> query = _context.PaymentTransactions
                .AsNoTracking()
                .Include(t => t.Client!)
                    .ThenInclude(c => c.Profile)
                .Include(t => t.ReceivedByUser)
                .Where(t => t.NetworkId == networkId.Value
                            && t.Client != null
                            && t.Client.NetworkId == networkId.Value
                            && collectionPointUserIdsQuery.Contains(t.ReceivedByUserId));

            if (!string.IsNullOrEmpty(selectedPointUserId))
            {
                query = query.Where(t => t.ReceivedByUserId == selectedPointUserId);
            }

            if (fromDt.HasValue)
            {
                query = query.Where(t => t.PaymentDate >= fromDt.Value);
            }

            if (toExclusive.HasValue)
            {
                query = query.Where(t => t.PaymentDate < toExclusive.Value);
            }

            bool hasFilter = fromDt.HasValue || toExclusive.HasValue || !string.IsNullOrEmpty(selectedPointUserId);
            List<PaymentTransaction> transactions = hasFilter
                ? await query.OrderByDescending(t => t.PaymentDate).Take(5000).ToListAsync()
                : await query.OrderByDescending(t => t.PaymentDate).Take(500).ToListAsync();

            HashSet<string> neededUserIds = transactions
                .Select(t => t.ReceivedByUserId)
                .Concat(companyPointUserIdSet)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.Ordinal);

            var pointNameRows = await _context.Users
                .AsNoTracking()
                .Where(u => neededUserIds.Contains(u.Id))
                .Select(u => new { u.Id, u.FullName, u.UserName })
                .ToListAsync();
            Dictionary<string, string> pointNames = pointNameRows
                .GroupBy(u => u.Id, StringComparer.Ordinal)
                .ToDictionary(
                    g => g.Key,
                    g =>
                    {
                        var u = g.First();
                        return string.IsNullOrWhiteSpace(u.FullName)
                            ? (u.UserName ?? u.Id)
                            : u.FullName!;
                    },
                    StringComparer.Ordinal);

            var accountIdPairs = await _context.CollectionPointAccounts
                .AsNoTracking()
                .Where(a => neededUserIds.Contains(a.UserId))
                .GroupBy(a => a.UserId)
                .Select(g => new { UserId = g.Key, Id = g.Min(a => a.Id) })
                .ToListAsync();
            Dictionary<string, int> accountIdsByUser = accountIdPairs
                .ToDictionary(x => x.UserId, x => x.Id, StringComparer.Ordinal);

            Dictionary<int, decimal> linkedCommission = await LoadLinkedCommissionByPaymentAsync(
                transactions.Select(t => t.Id).ToList());

            List<CollectionPointPaymentReportRow> rows = new();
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

                string pointName = pointNames.TryGetValue(t.ReceivedByUserId, out string? mappedName)
                    ? mappedName
                    : (t.ReceivedByUser?.FullName
                       ?? t.ReceivedByUser?.UserName
                       ?? t.ReceivedByUserId);
                accountIdsByUser.TryGetValue(t.ReceivedByUserId, out int accountId);

                rows.Add(new CollectionPointPaymentReportRow
                {
                    Sequence = sequence++,
                    PaymentDate = t.PaymentDate,
                    SubscriberName = t.Client?.Name ?? $"عميل رقم {t.ClientId}",
                    PhoneNumber = string.IsNullOrWhiteSpace(t.Client?.PhoneNumber) ? "—" : t.Client!.PhoneNumber!,
                    ProfileSpeed = BuildProfileSpeed(t.Client),
                    CollectionPointName = pointName,
                    CollectionPointAccountId = accountId > 0 ? accountId : null,
                    OperationType = t.OperationType ?? "ReceivePayment",
                    OperationTypeLabel = OperationTypeLabel(t.OperationType),
                    Amount = amount,
                    Commission = commission,
                    Total = total
                });
            }

            List<CollectionPointFilterOption> pointOptions = companyPointUserIdSet
                .Select(id => new CollectionPointFilterOption
                {
                    UserId = id,
                    DisplayName = pointNames.TryGetValue(id, out string? name)
                        ? name
                        : id
                })
                .OrderBy(o => o.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            CollectionPointPaymentsReportViewModel model = new()
            {
                From = from?.Date,
                To = to?.Date,
                CollectionPointUserId = selectedPointUserId,
                PrintedAt = DateTime.Now,
                TotalAmount = totalAmount,
                TotalCommission = totalCommission,
                GrandTotal = grandTotal,
                ResultCount = rows.Count,
                Rows = rows,
                CollectionPointOptions = pointOptions
            };

            ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, currentUser, _userManager);
            ViewBag.CurrentNetworkId = networkId.Value;
            ViewBag.CanManage = await _permissionService.HasPermissionAsync(User, "CollectionPointAccounts.Manage");
            return View(model);
        }

        /// <summary>أرصدة حسابات نقاط التحصيل التابعة للشركة.</summary>
        [RequirePermission("CollectionPointAccounts.View")]
        public async Task<IActionResult> Accounts()
        {
            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

            if (currentUser == null || !networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToRoute("networkManager-network");
            }

            IList<ApplicationUser> pointUsers = await _userManager.GetUsersInRoleAsync(RoleNames.CollectionPoint);
            List<string> pointUserIds = pointUsers
                .Where(u => u.NetworkId == networkId.Value)
                .Select(u => u.Id)
                .ToList();

            List<CollectionPointAccount> accounts = await _context.CollectionPointAccounts
                .Where(a => a.NetworkId == networkId.Value)
                .Include(a => a.User)
                .OrderByDescending(a => a.Balance)
                .ToListAsync();

            HashSet<string> existingAccountUserIds = accounts.Select(a => a.UserId).ToHashSet();
            List<string> missingUserIds = pointUserIds.Where(id => !existingAccountUserIds.Contains(id)).ToList();
            if (missingUserIds.Count > 0)
            {
                foreach (string? userId in missingUserIds)
                {
                    _context.CollectionPointAccounts.Add(new CollectionPointAccount
                    {
                        UserId = userId,
                        NetworkId = networkId.Value,
                        Balance = 0m,
                        CreatedAt = DateTime.Now,
                        UpdatedAt = DateTime.Now
                    });
                }
                await _context.SaveChangesAsync();

                accounts = await _context.CollectionPointAccounts
                    .Where(a => a.NetworkId == networkId.Value)
                    .Include(a => a.User)
                    .OrderByDescending(a => a.Balance)
                    .ToListAsync();
            }

            ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, currentUser, _userManager);
            ViewBag.CurrentNetworkId = networkId.Value;
            ViewBag.CanManage = await _permissionService.HasPermissionAsync(User, "CollectionPointAccounts.Manage");
            return View(accounts);
        }

        // GET: CollectionPoints/Create — الطلب يُقدَّم من صفحة تسجيل الدخول العامة فقط.
        [RequirePermission("CollectionPointAccounts.Manage")]
        public IActionResult Create()
        {
            TempData["Info"] = "يُرجى تقديم طلب إنشاء نقطة تحصيل من صفحة تسجيل الدخول العامة عبر «طلب إنشاء نقطة تحصيل». لا يشترط وجود مدير شركة.";
            return RedirectToAction(nameof(Accounts));
        }

        // POST: CollectionPoints/Create — معطّل؛ استخدم التسجيل العام.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("CollectionPointAccounts.Manage")]
        public IActionResult Create(CreateCollectionPointViewModel model)
        {
            TempData["Info"] = "يُرجى تقديم طلب إنشاء نقطة تحصيل من صفحة تسجيل الدخول العامة عبر «طلب إنشاء نقطة تحصيل». لا يشترط وجود مدير شركة.";
            return RedirectToAction(nameof(Accounts));
        }

        private static string ExtractValue(string? source, string label)
        {
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(label))
            {
                return string.Empty;
            }

            int idx = source.IndexOf(label, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                return string.Empty;
            }

            string value = source[(idx + label.Length)..].Trim();
            int lineBreak = value.IndexOfAny(new[] { '\r', '\n' });
            if (lineBreak >= 0)
            {
                value = value[..lineBreak].Trim();
            }

            return value;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("CollectionPointAccounts.Manage")]
        public async Task<IActionResult> ResetBalance(int id)
        {
            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

            if (currentUser == null || !networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction(nameof(Accounts));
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

                account.Balance = 0m;
                account.UpdatedAt = DateTime.Now;
                _context.Update(account);
                await _context.SaveChangesAsync();

                TempData["Success"] = $"تم تصفير رصيد نقطة التحصيل: {account.User?.UserName}";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ أثناء تصفير رصيد نقطة تحصيل {AccountId}", id);
                TempData["Error"] = $"حدث خطأ أثناء التصفير: {ex.Message}";
            }

            return RedirectToAction(nameof(Accounts));
        }

        // GET: CollectionPoints/Edit/5 - تعديل رصيد نقطة تحصيل (المبلغ فقط)
        [RequirePermission("CollectionPointAccounts.Manage")]
        public async Task<IActionResult> Edit(int id)
        {
            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

            if (currentUser == null || !networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction(nameof(Accounts));
            }

            CollectionPointAccount? account = await _context.CollectionPointAccounts
                .Include(a => a.User)
                .FirstOrDefaultAsync(a => a.Id == id && a.NetworkId == networkId.Value);

            if (account == null)
            {
                return NotFound();
            }

            EditCollectionPointViewModel model = new EditCollectionPointViewModel
            {
                Id = account.Id,
                UserId = account.UserId,
                UserName = account.User?.UserName ?? account.UserId,
                CurrentBalance = account.Balance,
                NewBalance = account.Balance
            };

            return View(model);
        }
    }
}
