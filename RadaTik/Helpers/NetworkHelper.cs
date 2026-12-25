using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using System.Linq;

namespace RadaTik.Helpers
{
    public static class NetworkHelper
    {
        /// <summary>
        /// التحقق من صلاحية الوصول إلى شبكة معينة حسب دور المستخدم.
        /// - SystemAdministrator: جميع الشبكات
        /// - NetworkAdministrator (مدير الشركة): الشبكة الرئيسية + الشبكات الفرعية التابعة لها
        /// - CompanyEmployee/EmployeeLegacy/Client/...: فقط شبكته
        /// </summary>
        public static async Task<bool> IsNetworkAccessibleAsync(
            HttpContext httpContext,
            ApplicationDbContext context,
            ApplicationUser? user,
            int networkId)
        {
            if (user == null)
            {
                return false;
            }

            // مدير النظام: يمكنه الوصول لأي شبكة
            if (httpContext.User.IsInRole(RoleNames.SystemAdministrator))
            {
                return await context.Networks.AnyAsync(n => n.Id == networkId);
            }

            // مدير الشركة: شبكته الرئيسية + الشبكات الفرعية التابعة لها
            if (httpContext.User.IsInRole(RoleNames.NetworkAdministrator))
            {
                if (user.NetworkId.HasValue && user.NetworkId.Value == networkId)
                {
                    return true;
                }

                if (!user.NetworkId.HasValue)
                {
                    return false;
                }

                return await context.Networks.AnyAsync(n => n.Id == networkId && n.ParentNetworkId == user.NetworkId.Value);
            }

            // المشترك: شبكة ملف العميل أو شبكة خادم MikroTik المرتبط به
            if (httpContext.User.IsInRole(RoleNames.Client))
            {
                if (user.ClientId is int clientId)
                {
                    var clientInfo = await context.Clients.AsNoTracking()
                        .Where(c => c.Id == clientId)
                        .Select(c => new { c.NetworkId, c.MikroTikServerId })
                        .FirstOrDefaultAsync();
                    if (clientInfo == null)
                    {
                        return false;
                    }

                    if (clientInfo.NetworkId == networkId)
                    {
                        return true;
                    }

                    if (user.NetworkId.HasValue && user.NetworkId.Value == networkId)
                    {
                        return true;
                    }

                    if (clientInfo.MikroTikServerId.HasValue)
                    {
                        return await context.MikroTikServers.AsNoTracking()
                            .AnyAsync(s => s.Id == clientInfo.MikroTikServerId.Value && s.NetworkId == networkId);
                    }

                    return false;
                }

                return user.NetworkId.HasValue && user.NetworkId.Value == networkId;
            }

            // باقي الأدوار: الشبكة المرتبطة مباشرة بالمستخدم فقط
            return user.NetworkId.HasValue && user.NetworkId.Value == networkId;
        }

        /// <summary>
        /// الحصول على معرف الشبكة المحددة حالياً من Session أو من المستخدم
        /// </summary>
        public static int? GetCurrentNetworkId(HttpContext httpContext, ApplicationDbContext context, ApplicationUser? user)
        {
            // محاولة الحصول من Session أولاً
            var sessionNetworkId = httpContext.Session.GetInt32("SelectedNetworkId");
            if (sessionNetworkId.HasValue)
            {
                // حماية: تأكد أن الشبكة في Session متاحة فعلاً لهذا المستخدم
                // ملاحظة: لا نستدعي async هنا لتجنب تغييرات كبيرة على توقيع الدالة، لذلك نستخدم Any() بشكل متزامن.
                // حجم الشبكات عادة صغير، وهذا يستخدم في كل طلب، لذا نُبقيه بسيطاً.
                if (user != null)
                {
                    // SystemAdministrator: يسمح بأي شبكة موجودة
                    if (httpContext.User.IsInRole(RoleNames.SystemAdministrator))
                    {
                        return context.Networks.Any(n => n.Id == sessionNetworkId.Value)
                            ? sessionNetworkId.Value
                            : null;
                    }

                    // NetworkAdministrator: الشبكة الرئيسية + الفرعية التابعة لها
                    if (httpContext.User.IsInRole(RoleNames.NetworkAdministrator))
                    {
                        if (user.NetworkId.HasValue && user.NetworkId.Value == sessionNetworkId.Value)
                        {
                            return sessionNetworkId.Value;
                        }

                        if (user.NetworkId.HasValue)
                        {
                            var ok = context.Networks.Any(n => n.Id == sessionNetworkId.Value && n.ParentNetworkId == user.NetworkId.Value);
                            if (ok)
                            {
                                return sessionNetworkId.Value;
                            }
                        }
                    }
                    else
                    {
                        // CompanyEmployee/EmployeeLegacy/Client/...: فقط شبكته
                        if (user.NetworkId.HasValue && user.NetworkId.Value == sessionNetworkId.Value)
                        {
                            return sessionNetworkId.Value;
                        }
                    }

                    // إذا كانت Session تحمل قيمة غير مسموحة، نفرغها ونعود لشبكة المستخدم
                    httpContext.Session.Remove("SelectedNetworkId");
                }
            }

            // إذا لم يكن في Session، استخدم شبكة المستخدم
            if (user?.NetworkId.HasValue == true)
            {
                // تعيينها في Session للاستخدام المستقبلي
                SetCurrentNetworkId(httpContext, user.NetworkId.Value);
                return user.NetworkId.Value;
            }

            return null;
        }

        /// <summary>
        /// تعيين الشبكة المحددة في Session
        /// </summary>
        public static void SetCurrentNetworkId(HttpContext httpContext, int networkId)
        {
            httpContext.Session.SetInt32("SelectedNetworkId", networkId);
        }

        /// <summary>
        /// الشركة/الشبكة مجمّدة عندما تكون حالتها Inactive، أو عندما تكون الشركة الأم مجمّدة.
        /// </summary>
        public static async Task<bool> IsNetworkOrCompanyFrozenAsync(
            ApplicationDbContext context,
            int networkId,
            CancellationToken cancellationToken = default)
        {
            var row = await context.Networks
                .AsNoTracking()
                .Where(n => n.Id == networkId)
                .Select(n => new { n.Status, n.ParentNetworkId })
                .FirstOrDefaultAsync(cancellationToken);

            if (row == null)
            {
                return false;
            }

            if (row.Status == NetworkStatus.Inactive)
            {
                return true;
            }

            if (!row.ParentNetworkId.HasValue)
            {
                return false;
            }

            NetworkStatus? parentStatus = await context.Networks
                .AsNoTracking()
                .Where(n => n.Id == row.ParentNetworkId.Value)
                .Select(n => (NetworkStatus?)n.Status)
                .FirstOrDefaultAsync(cancellationToken);

            return parentStatus == NetworkStatus.Inactive;
        }

        /// <summary>
        /// هل شركة المستخدم مجمّدة؟ يُفضَّل شبكة المشترك المرتبط، ثم شبكة المستخدم.
        /// </summary>
        public static async Task<bool> IsUserCompanyFrozenAsync(
            ApplicationDbContext context,
            ApplicationUser user,
            CancellationToken cancellationToken = default)
        {
            if (user.ClientId is int clientId)
            {
                int? clientNetworkId = await context.Clients
                    .AsNoTracking()
                    .Where(c => c.Id == clientId)
                    .Select(c => c.NetworkId)
                    .FirstOrDefaultAsync(cancellationToken);

                if (clientNetworkId is int networkId)
                {
                    return await IsNetworkOrCompanyFrozenAsync(context, networkId, cancellationToken);
                }
            }

            if (user.NetworkId is int userNetworkId)
            {
                return await IsNetworkOrCompanyFrozenAsync(context, userNetworkId, cancellationToken);
            }

            return false;
        }

        public static void ClearCurrentNetworkId(HttpContext httpContext)
        {
            httpContext.Session.Remove("SelectedNetworkId");
        }

        /// <summary>
        /// الحصول على قائمة الشبكات المتاحة للمستخدم
        /// </summary>
        public static async Task<List<Network>> GetAvailableNetworksAsync(ApplicationDbContext context, ApplicationUser? user, UserManager<ApplicationUser>? userManager = null)
        {
            if (user == null)
            {
                return [];
            }

            if (userManager != null)
            {
                var userRoles = await userManager.GetRolesAsync(user);
                
                // إذا كان مدير نظام، يمكنه رؤية جميع الشبكات
                if (userRoles.Contains(RoleNames.SystemAdministrator))
                {
                    return await context.Networks.OrderBy(n => n.Name).ToListAsync();
                }
                
                // إذا كان مدير شركة (NetworkAdministrator)، يمكنه الوصول لشبكته الرئيسية + الشبكات الفرعية التابعة لها
                if (userRoles.Contains(RoleNames.NetworkAdministrator))
                {
                    if (!user.NetworkId.HasValue)
                    {
                        return [];
                    }

                    var mainId = user.NetworkId.Value;
                    return await context.Networks
                        .Where(n => n.Id == mainId || n.ParentNetworkId == mainId)
                        .OrderBy(n => n.ParentNetworkId.HasValue) // الرئيسية أولاً
                        .ThenBy(n => n.Name)
                        .ToListAsync();
                }

                // موظف شركة/عميل/نقطة تحصيل: شبكة واحدة فقط
                if (userRoles.Contains(RoleNames.CompanyEmployee) ||
                    userRoles.Contains(RoleNames.EmployeeLegacy) ||
                    userRoles.Contains(RoleNames.Client) ||
                    userRoles.Contains(RoleNames.CollectionPoint))
                {
                    if (!user.NetworkId.HasValue)
                    {
                        return [];
                    }

                    var network = await context.Networks.Where(n => n.Id == user.NetworkId.Value).ToListAsync();
                    return network;
                }
            }

            return [];
        }
    }
}
