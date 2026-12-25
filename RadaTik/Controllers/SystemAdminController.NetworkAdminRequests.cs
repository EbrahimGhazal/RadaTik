using Microsoft.AspNetCore.Mvc;

namespace RadaTik.Controllers
{
    public partial class SystemAdminController
    {
        /// <summary>
        /// طلبات مديري الشركة (اعتماد طلبات التسجيل)
        /// </summary>
        public IActionResult NetworkAdminRequests()
        {
            // Keep SystemAdministrator UX under /systemAdmin/*
            return RedirectToRoute("systemAdmin-joinRequests");
        }
    }
}
