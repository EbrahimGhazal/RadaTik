using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.ViewModels.Receipts;

namespace RadaTik.Areas.SystemAdmin.Controllers;

[Area("SystemAdmin")]
[Authorize(Roles = RoleNames.SystemAdministrator)]
public class ReceiptsController : Controller
{
    private readonly ApplicationDbContext _context;

    public ReceiptsController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        DateTime? from = null,
        DateTime? to = null,
        string? q = null,
        string? source = null,
        string? method = null,
        int page = 1,
        int pageSize = SystemAdminReceiptsIndex.DefaultPageSize)
    {
        ViewData["Title"] = "سجل القبض المركزي";
        ViewData["BodyClass"] = "sysadmin-receipts-index";

        DateTime? fromDt = from?.Date;
        DateTime? toExclusive = to?.Date.AddDays(1);

        var companyQ = _context.NetworkTopUpRequests
            .AsNoTracking()
            .Include(r => r.Network)
            .Include(r => r.PaymentMethod)
            .Include(r => r.RequestedByUser)
            .Include(r => r.DecidedByUser)
            .Where(r => r.Status == NetworkTopUpRequestStatus.Approved && r.DecidedAt != null);

        if (fromDt.HasValue) companyQ = companyQ.Where(r => r.DecidedAt!.Value >= fromDt.Value);
        if (toExclusive.HasValue) companyQ = companyQ.Where(r => r.DecidedAt!.Value < toExclusive.Value);

        var cpQ = _context.CollectionPointTopUpRequests
            .AsNoTracking()
            .Include(r => r.PaymentMethod)
            .Include(r => r.CollectionPointAccount)
                .ThenInclude(a => a!.User)
            .Include(r => r.CollectionPointAccount)
                .ThenInclude(a => a!.Network)
            .Include(r => r.RequestedByUser)
            .Include(r => r.ProcessedByUser)
            .Where(r =>
                r.RequestTargetType == CollectionPointTopUpTarget.SystemAdmin &&
                r.Status == CollectionPointTopUpStatus.Approved &&
                r.ProcessedAt != null);

        if (fromDt.HasValue) cpQ = cpQ.Where(r => r.ProcessedAt!.Value >= fromDt.Value);
        if (toExclusive.HasValue) cpQ = cpQ.Where(r => r.ProcessedAt!.Value < toExclusive.Value);

        var company = await companyQ.OrderByDescending(r => r.DecidedAt).ToListAsync();
        var cps = await cpQ.OrderByDescending(r => r.ProcessedAt).ToListAsync();

        var rows = new List<ReceiptRowViewModel>(company.Count + cps.Count);

        foreach (var r in company)
        {
            rows.Add(new ReceiptRowViewModel
            {
                SourceType = ReceiptSourceType.CompanyTopUp,
                SourceId = r.Id,
                ApprovedAt = r.DecidedAt!.Value,
                ApprovedBy = r.DecidedByUser?.FullName ?? r.DecidedByUser?.UserName ?? r.DecidedByUserId,
                PartyName = r.Network?.Name,
                PaymentMethod = r.PaymentMethod?.Name ?? r.Method ?? "—",
                ReferenceNumber = r.ReferenceNumber,
                AmountSYP = r.Amount,
                AmountUSD = 0m,
                ReceiptImagePath = r.ReceiptImagePath,
                Notes = r.Notes
            });
        }

        foreach (var r in cps)
        {
            rows.Add(new ReceiptRowViewModel
            {
                SourceType = ReceiptSourceType.CollectionPointTopUp,
                SourceId = r.Id,
                ApprovedAt = r.ProcessedAt!.Value,
                ApprovedBy = r.ProcessedByUser?.FullName ?? r.ProcessedByUser?.UserName ?? r.ProcessedByUserId,
                PartyName = r.CollectionPointAccount?.User?.UserName ?? r.RequestedByUser?.UserName,
                PaymentMethod = r.PaymentMethod?.Name ?? r.Method ?? "—",
                ReferenceNumber = r.ReferenceNumber,
                AmountSYP = r.Amount,
                AmountUSD = 0m,
                ReceiptImagePath = r.ReceiptImagePath,
                Notes = r.Notes
            });
        }

        SystemAdminReceiptsPageResult result = SystemAdminReceiptsIndex.Build(rows, q, source, method, page, pageSize);

        var vm = new ReceiptsIndexViewModel
        {
            Title = "سجل القبض المركزي",
            From = fromDt,
            To = to?.Date,
            Query = result.Query,
            Source = result.Source,
            MethodFilter = result.MethodFilter,
            Page = result.Page,
            PageSize = result.PageSize,
            TotalPages = result.TotalPages,
            MatchedCount = result.MatchedCount,
            CompanyCount = result.CompanyCount,
            CollectionCount = result.CollectionCount,
            Methods = result.Methods.ToList(),
            TotalCount = result.MatchedCount,
            TotalSYP = result.TotalSYP,
            TotalUSD = result.TotalUSD,
            ByMethod = result.ByMethod.ToList(),
            Items = result.PageItems.ToList()
        };

        return View(vm);
    }
}
