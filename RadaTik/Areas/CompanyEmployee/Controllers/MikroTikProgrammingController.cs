using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.MikroTikProgramming;
using global::RadaTik.Data;

namespace RadaTik.Areas.CompanyEmployee.Controllers;

[Area("CompanyEmployee")]
[Authorize(Roles = RoleNames.CompanyEmployee + "," + RoleNames.EmployeeLegacy)]
public class MikroTikProgrammingController : CompanyAdmin.Controllers.MikroTikProgrammingController
{
    public MikroTikProgrammingController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IMikroTikProgrammingService programming)
        : base(db, userManager, programming)
    {
    }
}
