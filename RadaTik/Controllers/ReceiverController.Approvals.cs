using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.Services.PricingPreview;
using RadaTik.Services;
using RadaTik.ViewModels;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;

namespace RadaTik.Controllers
{

    public partial class ReceiverController
    {

        private async Task CreateManagerApprovalNotificationsAsync(
            int companyNetworkId,
            string actorUserId,
            string featureKey,
            int requestId)
        {
            HashSet<string> recipients = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<int> companyScope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(_context, companyNetworkId);

            string? managerUserId = await _context.Networks
                .AsNoTracking()
                .Where(n => n.Id == companyNetworkId)
                .Select(n => n.ManagerUserId)
                .FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(managerUserId))
            {
                recipients.Add(managerUserId);
            }

            List<string> roleUserIds = await _context.Users
                .AsNoTracking()
                .Where(u => u.NetworkId.HasValue && companyScope.Contains(u.NetworkId.Value))
                .Join(_context.UserRoles.AsNoTracking(), u => u.Id, ur => ur.UserId, (u, ur) => new { u.Id, ur.RoleId })
                .Join(_context.Roles.AsNoTracking().Where(r => r.Name == RoleNames.NetworkAdministrator),
                    x => x.RoleId,
                    r => r.Id,
                    (x, _) => x.Id)
                .Distinct()
                .ToListAsync();
            foreach (string uid in roleUserIds)
            {
                recipients.Add(uid);
            }

            if (recipients.Count == 0)
            {
                return;
            }

            string actionLabel = featureKey == FeatureKeys.Receivers ? "المستقبل" : "الخدمة";
            DateTime now = DateTime.Now;
            IEnumerable<UserNotification> rows = recipients.Select(uid => new UserNotification
            {
                Key = $"EmployeeApprovalPending:{featureKey}:{requestId}:{uid}:{Guid.NewGuid():N}",
                UserId = uid,
                NetworkId = companyNetworkId,
                Type = NotificationType.SubscriptionExpiring,
                Title = "طلب موافقة جديد من موظف",
                Message = $"يوجد طلب {actionLabel} من موظف بانتظار اعتمادك.",
                CreatedAt = now,
                IsRead = false
            });

            _context.UserNotifications.AddRange(rows);
            await _context.SaveChangesAsync();
        }
    }
}
