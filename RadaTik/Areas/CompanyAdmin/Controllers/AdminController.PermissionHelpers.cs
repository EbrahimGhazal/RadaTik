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
    private async Task<HashSet<string>> GetEnabledFeatureKeysAsync(int selectedNetworkId)
    {
        HashSet<string> featureKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            FeatureKeys.Users // صفحة إدارة المستخدمين نفسها
        };

        // إتاحة كل خدمات مصفوفة صلاحيات الموظف دائماً لمدير الشركة
        // حتى لو لم تُسجل اشتراكاتها بعد في NetworkServiceSubscriptions.
        foreach (string supportedKey in EmployeeServicePermissionMatrix.GetSupportedFeatureKeys())
        {
            featureKeys.Add(supportedKey);
        }

        int effectiveNetworkId = selectedNetworkId;
        Network? selectedNetwork = await _context.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
        if (selectedNetwork?.ParentNetworkId != null)
        {
            effectiveNetworkId = selectedNetwork.ParentNetworkId.Value;
        }

        DateTime now = DateTime.Now;
        List<string> subscribedFeatureKeys = await _context.NetworkServiceSubscriptions
            .AsNoTracking()
            .Where(s =>
                s.NetworkId == effectiveNetworkId &&
                s.Status == NetworkServiceSubscriptionStatus.Active &&
                s.ExpiresAt > now)
            .Select(s => s.FeatureKey)
            .ToListAsync();

        foreach (string key in subscribedFeatureKeys)
        {
            featureKeys.Add(key);
        }

        // دعم التوافق مع الجدول القديم (NetworkFeatures) إن وُجدت بيانات فيه
        List<string> legacyEnabledFeatures = await _context.NetworkFeatures
            .AsNoTracking()
            .Where(f => f.NetworkId == effectiveNetworkId && f.IsEnabled)
            .Select(f => f.Key)
            .ToListAsync();

        foreach (string key in legacyEnabledFeatures)
        {
            featureKeys.Add(key);
        }

        return featureKeys;
    }

    private async Task<List<int>> GetAllowedPermissionIdsAsync(int selectedNetworkId, List<int> requestedIds)
    {
        if (requestedIds.Count == 0)
        {
            return [];
        }

        HashSet<string> enabledFeatureKeys = await GetEnabledFeatureKeysAsync(selectedNetworkId);
        List<Permission> allPermissions = await _context.Permissions.AsNoTracking().ToListAsync();
        HashSet<int> allowed = EmployeeServicePermissionMatrix.GetAllowedPermissionIds(enabledFeatureKeys, allPermissions);

        return requestedIds
            .Distinct()
            .Where(id => allowed.Contains(id))
            .ToList();
    }

    /// <summary>
    /// صفحة المستخدمين داخل الشبكة الحالية مع إمكانية التصفية حسب النوع (مشتركين، نقاط بيع، موظفين)
    /// </summary>
}
