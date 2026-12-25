using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;

namespace RadaTik.Controllers
{

    public partial class SystemAdminController
    {

        /// <summary>
        /// الشركات ومدراء الشركة
        /// </summary>
        public IActionResult NetworksAndAdmins()
        {
            // Ensure SystemAdmin stays within its Area UI.
            return RedirectToAction("Index", "Network", new { area = "SystemAdmin" });
        }
    }
}
