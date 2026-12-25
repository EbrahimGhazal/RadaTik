using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Regulatory;
using RadaTik.Security;
using RadaTik.Services.Regulatory;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkAdministrator)]
public class RegulatoryAccessController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IRegulatoryAccessService _regulatory;

    public RegulatoryAccessController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IRegulatoryAccessService regulatory)
    {
        _db = db;
        _userManager = userManager;
        _regulatory = regulatory;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? tab, CancellationToken ct)
    {
        ViewData["Title"] = "وصول الهيئة الناظمة";
        ViewData["Tab"] = NormalizeTab(tab);
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        RegulatoryAdminPage? page = await _regulatory.GetAdminPageAsync(networkId.Value, ct);
        return page == null ? NotFound() : View(page);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAccount(
        string userName,
        string password,
        string? fullName,
        string? displayLabel,
        DateTime? expiresAtLocal,
        string? notes,
        CancellationToken ct)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        ApplicationUser? current = await _userManager.GetUserAsync(User);
        DateTime? expiresUtc = expiresAtLocal.HasValue
            ? DateTime.SpecifyKind(expiresAtLocal.Value, DateTimeKind.Local).ToUniversalTime()
            : null;

        (bool ok, string message) = await _regulatory.CreateAccountAsync(
            networkId.Value,
            current?.Id ?? "",
            new RegulatoryCreateAccountCommand
            {
                UserName = userName,
                Password = password,
                FullName = fullName,
                DisplayLabel = displayLabel ?? "الهيئة الناظمة للاتصالات والبريد",
                ExpiresAtUtc = expiresUtc,
                Notes = notes
            },
            ct);

        TempData[ok ? "Success" : "Error"] = message;
        return RedirectToTab("accounts");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleAccount(int id, bool isActive, CancellationToken ct)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        (bool ok, string message) = await _regulatory.SetAccountActiveAsync(networkId.Value, id, isActive, ct);
        TempData[ok ? "Success" : "Error"] = message;
        return RedirectToTab("accounts");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePolicy(
        RegulatoryScopeMode sectorsScope,
        RegulatoryScopeMode serversScope,
        RegulatoryScopeMode clientsScope,
        RegulatoryScopeMode employeesScope,
        bool showClientPhone,
        bool showClientAddress,
        bool showClientSid,
        bool showSectorLocations,
        bool autoIncludeNewClientsOnServers,
        bool showEmployeePhone,
        bool showEmployeeEmail,
        string[]? sectorKeys,
        string[]? serverKeys,
        string[]? clientKeys,
        string[]? clientServerKeys,
        string[]? employeeKeys,
        CancellationToken ct)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        ApplicationUser? current = await _userManager.GetUserAsync(User);
        (bool ok, string message) = await _regulatory.SavePolicyAsync(
            networkId.Value,
            current?.Id ?? "",
            new RegulatoryPolicySaveCommand
            {
                SectorsScope = sectorsScope,
                ServersScope = serversScope,
                ClientsScope = clientsScope,
                EmployeesScope = employeesScope,
                ShowClientPhone = showClientPhone,
                ShowClientAddress = showClientAddress,
                ShowClientSid = showClientSid,
                ShowSectorLocations = showSectorLocations,
                AutoIncludeNewClientsOnServers = autoIncludeNewClientsOnServers,
                ShowEmployeePhone = showEmployeePhone,
                ShowEmployeeEmail = showEmployeeEmail,
                SectorKeys = sectorKeys ?? [],
                ServerKeys = serverKeys ?? [],
                ClientKeys = clientKeys ?? [],
                ClientServerKeys = clientServerKeys ?? [],
                EmployeeKeys = employeeKeys ?? []
            },
            ct);

        TempData[ok ? "Success" : "Error"] = message;
        return RedirectToTab("policy");
    }

    private static string NormalizeTab(string? tab) =>
        tab?.Trim().ToLowerInvariant() switch
        {
            "policy" => "policy",
            "audit" => "audit",
            _ => "accounts"
        };

    private IActionResult RedirectToTab(string tab) =>
        RedirectToRoute("networkManager-regulatory-access", new { tab });

    private async Task<int?> CurrentNetworkIdAsync()
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        return NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
    }

    private IActionResult NeedNetwork()
    {
        TempData["Error"] = "اختر شبكة الشركة أولاً.";
        return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
    }
}
