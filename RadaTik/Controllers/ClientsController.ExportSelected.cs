using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;

namespace RadaTik.Controllers;

public partial class ClientsController
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    [RequirePermission("Clients.Export")]
    public async Task<IActionResult> ExportSelectedExcel(int[]? clientIds = null)
    {
        (string? error, SelectedClientsExportViewModel? model) = await TryBuildSelectedExportAsync(clientIds);
        if (error != null || model == null)
        {
            if (IsAjaxRequest())
            {
                return BadRequest(new { ok = false, error });
            }

            TempData["Error"] = error ?? "تعذر التصدير.";
            return RedirectToAction(nameof(Index));
        }

        string fileName = CompanyBusinessExcelHelper.SanitizeFileName(
            $"مشتركين_محددون_{model.Count}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");

        byte[] bytes = CompanyBusinessExcelHelper.BuildWorkbook(ws =>
        {
            ws.Cell(1, 1).Value = model.Title;
            ws.Cell(2, 1).Value = $"{model.CompanyName} — {model.GeneratedAtLabel} — العدد: {model.Count}";
            ws.Range(1, 1, 1, Math.Max(1, model.Headers.Length)).Merge();
            ws.Range(2, 1, 2, Math.Max(1, model.Headers.Length)).Merge();
            ws.Row(1).Style.Font.Bold = true;

            int headerRow = 4;
            for (int c = 0; c < model.Headers.Length; c++)
            {
                ws.Cell(headerRow, c + 1).Value = model.Headers[c];
            }

            ws.Row(headerRow).Style.Font.Bold = true;

            int row = headerRow + 1;
            foreach (IReadOnlyList<string> dataRow in model.Rows)
            {
                for (int c = 0; c < dataRow.Count; c++)
                {
                    ws.Cell(row, c + 1).Value = dataRow[c];
                }

                row++;
            }
        });

        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    [RequirePermission("Clients.Export")]
    public async Task<IActionResult> ExportSelectedPrint(int[]? clientIds = null)
    {
        (string? error, SelectedClientsExportViewModel? model) = await TryBuildSelectedExportAsync(clientIds);
        if (error != null || model == null)
        {
            TempData["Error"] = error ?? "تعذر التصدير.";
            return RedirectToAction(nameof(Index));
        }

        ViewData["Title"] = model.Title;
        return View("ExportSelectedPrint", model);
    }

    private async Task<(string? Error, SelectedClientsExportViewModel? Model)> TryBuildSelectedExportAsync(
        int[]? clientIds)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return ("يجب تسجيل الدخول.", null);
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return ("يرجى تحديد شبكة أولاً.", null);
        }

        return await _app.SelectedExport.BuildSelectedExportAsync(networkId.Value, clientIds ?? []);
    }

    private bool IsAjaxRequest()
    {
        string? requestedWith = Request.Headers["X-Requested-With"].FirstOrDefault();
        return string.Equals(requestedWith, "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);
    }
}
