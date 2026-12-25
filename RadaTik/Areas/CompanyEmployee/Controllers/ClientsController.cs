using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using global::RadaTik.Data;
using global::RadaTik.Models;
using global::RadaTik.Helpers;
using global::RadaTik.Security;
using global::RadaTik.Services.Clients;

namespace RadaTik.Areas.CompanyEmployee.Controllers;

[Area("CompanyEmployee")]
[Authorize(Roles = RoleNames.CompanyEmployee + "," + RoleNames.EmployeeLegacy)]
public class ClientsController : global::RadaTik.Controllers.ClientsController
{
    public ClientsController(
        ApplicationDbContext context,
        IClientApplicationServices clientApp,
        UserManager<ApplicationUser> userManager,
        ILogger<global::RadaTik.Controllers.ClientsController> logger)
        : base(context, clientApp, userManager, logger)
    {
    }

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        base.OnActionExecuting(context);
        string? action = context.RouteData.Values["action"]?.ToString();
        if (string.Equals(action, "Edit", StringComparison.OrdinalIgnoreCase))
        {
            ViewBag.IsEmployee = true;
            ViewBag.ApplyMikroTikChanges = false;
        }
    }

    /// <summary>
    /// نفس تصميم/عرض قائمة مشتركي مدير الشركة، مع بوابات صلاحيات الموظف في الواجهة.
    /// </summary>
    protected override string ClientsIndexViewName =>
        "~/Areas/CompanyAdmin/Views/Clients/Index.cshtml";

    protected override async Task<IActionResult> BindIndexViewAsync(ClientIndexPageModel page)
    {
        ViewData["ClientsAudience"] = "employee";
        ViewData["NewSubscriberRouteName"] = "employee-new-subscriber-wizard";
        return await base.BindIndexViewAsync(page);
    }

    [HttpGet]
    [RequirePermission("Clients.Create")]
    public new IActionResult Create() =>
        RedirectToRoute("employee-new-subscriber-wizard");

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("Clients.Create")]
    public new Task<IActionResult> Create(
        [Bind("Id,Name,SID,UserName,Password,ProfileId,PhoneNumber,ResidenceAddress,Occupation,Workplace,Latitude,Longitude,PowerSource,Building,Floor,IsActive,ReceiverId,Service,Address,MikroTikServerId,ServiceStartDate,AccountExpirationDate,IsVip,VipNote,VipBenefitKind,VipDiscountPercent")]
        Client client,
        string? dbUserName,
        string? dbPassword) =>
        base.Create(client, dbUserName, dbPassword);
}
