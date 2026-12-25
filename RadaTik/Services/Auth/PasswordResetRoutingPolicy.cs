using RadaTik.Security;

namespace RadaTik.Services.Auth;

/// <summary>
/// جهة مراجعة طلب استعادة كلمة المرور اليدوي.
/// </summary>
public enum PasswordResetAudience
{
    /// <summary>موظف أو مشترك → مدير الشركة التابعة لها.</summary>
    CompanyAdmin = 1,

    /// <summary>مدير شركة أو نقطة تحصيل (أو موظف نظام) → مدير النظام.</summary>
    SystemAdmin = 2
}

/// <summary>
/// نتيجة تقييم أدوار الحساب لمسار الاستعادة.
/// </summary>
public sealed record PasswordResetEligibility(
    bool CanRequest,
    bool ForceAdminRequest,
    PasswordResetAudience AdminAudience,
    string AdminConfirmationMessage);

public interface IPasswordResetRoutingPolicy
{
    /// <summary>
    /// يحدد إن كان الحساب مؤهلاً، وهل يُجبر على طلب يدوي، وإلى أي جهة يُوجَّه.
    /// </summary>
    PasswordResetEligibility Evaluate(IEnumerable<string> roles);
}

/// <summary>
/// سياسة توجيه استعادة كلمة المرور حسب الدور (بدون اعتماد على الواجهة).
/// </summary>
public sealed class PasswordResetRoutingPolicy : IPasswordResetRoutingPolicy
{
    public PasswordResetEligibility Evaluate(IEnumerable<string> roles)
    {
        HashSet<string> roleSet = new(
            (roles ?? Array.Empty<string>()).Where(r => !string.IsNullOrWhiteSpace(r)),
            StringComparer.OrdinalIgnoreCase);

        bool isCollectionPoint = roleSet.Contains(RoleNames.CollectionPoint);
        bool isCompanyManager = roleSet.Contains(RoleNames.NetworkAdministrator);
        bool isSystemEmployee = roleSet.Contains(RoleNames.SystemEmployee);

        bool escalateToSystemAdmin = isCollectionPoint || isCompanyManager || isSystemEmployee;

        bool isCompanyEmployee =
            roleSet.Contains(RoleNames.CompanyEmployee) ||
            roleSet.Contains(RoleNames.EmployeeLegacy);

        bool isClient = roleSet.Contains(RoleNames.Client);

        bool canRequest = escalateToSystemAdmin || isCompanyEmployee || isClient;
        if (!canRequest)
        {
            return new PasswordResetEligibility(
                CanRequest: false,
                ForceAdminRequest: false,
                AdminAudience: PasswordResetAudience.CompanyAdmin,
                AdminConfirmationMessage: string.Empty);
        }

        // مسار البريد مخفي حالياً: كل الطلبات المؤهلة تُوجَّه يدوياً حسب الدور.
        if (escalateToSystemAdmin)
        {
            return new PasswordResetEligibility(
                CanRequest: true,
                ForceAdminRequest: true,
                AdminAudience: PasswordResetAudience.SystemAdmin,
                AdminConfirmationMessage: "تم إرسال طلبك إلى مدير النظام للمراجعة.");
        }

        return new PasswordResetEligibility(
            CanRequest: true,
            ForceAdminRequest: true,
            AdminAudience: PasswordResetAudience.CompanyAdmin,
            AdminConfirmationMessage: "تم إرسال طلبك إلى مدير الشركة للمراجعة.");
    }
}
