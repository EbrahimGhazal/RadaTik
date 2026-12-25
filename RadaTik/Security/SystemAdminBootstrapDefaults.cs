namespace RadaTik.Security;

/// <summary>
/// بيانات حساب مدير النظام الافتراضي عند إنشاء قاعدة البيانات لأول مرة.
/// كلمة المرور لا تُكتب في المصدر؛ تُقرأ من RADATIK_BOOTSTRAP_ADMIN_PASSWORD.
/// </summary>
public static class SystemAdminBootstrapDefaults
{
    public const string UserName = "admin";
    public const string Email = "admin@radatik.local";
    public const string FullName = "مدير النظام";
    public const string PasswordEnvironmentVariable = "RADATIK_BOOTSTRAP_ADMIN_PASSWORD";

    public static string? ResolveBootstrapPassword()
    {
        string? password = Environment.GetEnvironmentVariable(PasswordEnvironmentVariable);
        return string.IsNullOrWhiteSpace(password) ? null : password.Trim();
    }
}
