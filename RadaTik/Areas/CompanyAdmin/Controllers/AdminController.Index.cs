using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Models.Business;
using global::RadaTik.Services;
using global::RadaTik.Services.PricingPreview;
using global::RadaTik.ViewModels.Admin;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class AdminController
{
    public async Task<IActionResult> Index(string? q = null, string? type = null)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

        if (currentUser == null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        // إذا كان النوع هو "clients" نعرض صفحة خاصة بالمشتركين
        if (!string.IsNullOrWhiteSpace(type) &&
            type.Equals("clients", StringComparison.OrdinalIgnoreCase))
        {
            return await ClientsList(q, networkId.Value);
        }

        // جميع المستخدمين المرتبطين بهذه الشبكة (باستثناء مدير النظام)
        IQueryable<ApplicationUser> usersQuery = _userManager.Users
            .Where(u => u.NetworkId == networkId.Value)
            .OrderBy(u => u.UserName)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            usersQuery = usersQuery.Where(u =>
                (u.UserName != null && u.UserName.Contains(q)) ||
                (u.FullName != null && u.FullName.Contains(q)) ||
                (u.Email != null && u.Email.Contains(q)) ||
                (u.PhoneNumber != null && u.PhoneNumber.Contains(q)));
        }

        List<ApplicationUser> users = await usersQuery.ToListAsync();

        List<global::RadaTik.Controllers.AdminUserListItem> model = new List<global::RadaTik.Controllers.AdminUserListItem>();
        foreach (ApplicationUser? u in users)
        {
            IList<string> roles = await _userManager.GetRolesAsync(u);

            model.Add(new global::RadaTik.Controllers.AdminUserListItem
            {
                Id = u.Id,
                UserName = u.UserName ?? "",
                FullName = u.FullName ?? "",
                Email = u.Email ?? "",
                PhoneNumber = u.PhoneNumber ?? "",
                IsActive = u.IsActive,
                Roles = string.Join(", ", roles),
                EmployeeDepartment = u.EmployeeDepartment,
                EmployeeDepartmentName = EmployeeDepartmentTemplates.GetDisplayName(u.EmployeeDepartment),
                CreatedDate = u.CreatedDate,
                LastUpdated = u.LastUpdated
            });
        }

        // تصفية حسب النوع المطلوب
        string? filterTitle = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            type = type.ToLowerInvariant();
            switch (type)
            {
                case "clients":
                    filterTitle = "المشتركين";
                    break;
                case "points":
                    filterTitle = "نقاط البيع";
                    break;
                case "employees":
                    filterTitle = "الموظفين";
                    break;
            }
        }

        if (string.Equals(type, "employees", StringComparison.OrdinalIgnoreCase))
        {
            model = model
                .Where(u =>
                {
                    IEnumerable<string> roles = u.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Trim());
                    return roles.Contains(RoleNames.CompanyEmployee) || roles.Contains(RoleNames.EmployeeLegacy);
                })
                .ToList();
        }
        else if (string.Equals(type, "clients", StringComparison.OrdinalIgnoreCase))
        {
            model = model
                .Where(u => u.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(r => r.Trim())
                    .Contains(RoleNames.Client))
                .ToList();
        }
        else if (string.Equals(type, "points", StringComparison.OrdinalIgnoreCase))
        {
            model = model
                .Where(u => u.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(r => r.Trim())
                    .Contains(RoleNames.CollectionPoint))
                .ToList();
        }

        ViewBag.Search = q;
        ViewBag.NetworkId = networkId.Value;
        ViewBag.Type = type;
        ViewBag.FilterTitle = filterTitle;

        return View(model);
    }

    /// <summary>
    /// عرض جميع المشتركين التابعين لمدير الشركة مع معلومات الشبكة والقطاع والسيرفر
    /// </summary>
    private async Task<IActionResult> ClientsList(string? q, int networkId)
    {
        IQueryable<Client> clientsQuery = _context.Clients
            .Where(c => c.NetworkId == networkId)
            .Include(c => c.Network)
            .Include(c => c.Receiver)
                .ThenInclude(r => r!.Sector)
            .Include(c => c.MikroTikServer)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            clientsQuery = clientsQuery.Where(c =>
                (c.Name != null && c.Name.Contains(q)) ||
                (c.UserName != null && c.UserName.Contains(q)) ||
                (c.Receiver != null && c.Receiver.Name != null && c.Receiver.Name.Contains(q)) ||
                (c.Receiver != null && c.Receiver.Sector != null && c.Receiver.Sector.Name != null && c.Receiver.Sector.Name.Contains(q)) ||
                (c.MikroTikServer != null && c.MikroTikServer.Name != null && c.MikroTikServer.Name.Contains(q)));
        }

        List<Client> clients = await clientsQuery.ToListAsync();

        List<global::RadaTik.Controllers.AdminClientListItem> model = clients.Select(c => new global::RadaTik.Controllers.AdminClientListItem
        {
            Id = c.Id,
            NetworkName = c.Network?.Name ?? "",
            ClientName = c.Name ?? "",
            UserName = c.UserName ?? "",
            ReceiverName = c.Receiver?.Name ?? "",
            SectorName = c.Receiver?.Sector?.Name ?? "",
            CreatedDate = c.CreatedDate,
            ExpirationDate = c.AccountExpirationDate,
            LastUpdated = c.LastUpdated,
            ServerName = c.MikroTikServer?.Name ?? ""
        }).ToList();

        ViewBag.Search = q;
        ViewBag.NetworkId = networkId;
        ViewBag.Type = "clients";
        ViewBag.FilterTitle = "المشتركين";

        return View("Clients", model);
    }
}
