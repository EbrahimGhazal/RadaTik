using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;

namespace RadaTik.Helpers;

/// <summary>يملأ ViewBag بمسارات ختم/توقيع الشركة لصفحات الطباعة.</summary>
public static class PrintStampSignatureHelper
{
  public static async Task ApplyToViewBagAsync(
    Controller controller,
    ApplicationDbContext db,
    int companyNetworkId,
    CancellationToken ct = default)
  {
    var paths = await db.CompanyDocumentAppearances
      .AsNoTracking()
      .Where(a => a.CompanyNetworkId == companyNetworkId)
      .Select(a => new { a.StampImagePath, a.SignatureImagePath })
      .FirstOrDefaultAsync(ct);

    controller.ViewBag.StampImagePath = paths?.StampImagePath;
    controller.ViewBag.SignatureImagePath = paths?.SignatureImagePath;
  }
}
