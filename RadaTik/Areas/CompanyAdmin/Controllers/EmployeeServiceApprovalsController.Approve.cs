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
using global::RadaTik.Services;
using global::RadaTik.Services.Clients;
using global::RadaTik.Services.MikroTik;
using global::RadaTik.Services.PricingPolicies;
using global::RadaTik.Models.Business;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class EmployeeServiceApprovalsController
{

    private async Task ApproveClientCreateAsync(int clientId, IReadOnlyCollection<int> companyScope, string? payloadJson, string managerUserId)
    {
        ClientApprovalPayload? payload = EmployeeApprovalRequestHelper.DeserializePayload<ClientApprovalPayload>(payloadJson);

        Client? client = await _context.Clients
            .FirstOrDefaultAsync(c =>
                c.Id == clientId &&
                c.NetworkId.HasValue &&
                companyScope.Contains(c.NetworkId.Value));
        if (client == null)
        {
            throw new InvalidOperationException("تعذر العثور على المشترك المطلوب.");
        }

        if (!client.MikroTikServerId.HasValue)
        {
            throw new InvalidOperationException("لا يمكن اعتماد المشترك دون خادم MikroTik.");
        }

        string? dbUserName = string.IsNullOrWhiteSpace(payload?.DbUserName) ? client.UserName : payload.DbUserName.Trim();
        if (string.IsNullOrWhiteSpace(dbUserName))
        {
            throw new InvalidOperationException("بيانات حساب النظام غير مكتملة لإنشاء المشترك.");
        }

        ApplicationUser? existingIdentityUser = await _userManager.FindByNameAsync(dbUserName);
        if (existingIdentityUser != null && existingIdentityUser.ClientId != client.Id)
        {
            throw new InvalidOperationException("اسم مستخدم حساب النظام مستخدم مسبقاً.");
        }

        string dbPassword = string.Empty;
        if (existingIdentityUser == null
            && !ClientPasswordRules.TryResolvePortalPassword(
                payload?.DbPassword,
                client.Password,
                out dbPassword,
                out string portalPasswordError))
        {
            throw new InvalidOperationException(portalPasswordError);
        }

        client.IsActive = true;
        client.ConnectionStatus = "مفعل";
        client.LastUpdated = DateTime.Now;

        try
        {
            await _mikroTikService.AddPPPoEUser(client, HttpContext.RequestAborted);
        }
        catch (Exception ex) when (MikroTikApiSupport.IsAlreadyExistsMessage(ex))
        {
            _logger.LogInformation(
                "PPPoE user {UserName} already exists on MikroTik during employee client-create approval for client {ClientId}.",
                client.UserName,
                client.Id);
        }

        if (existingIdentityUser == null)
        {
            string userEmail = dbUserName.Contains("@", StringComparison.Ordinal)
                ? dbUserName
                : $"{dbUserName}@radatik.local";
            ApplicationUser newUser = new ApplicationUser
            {
                UserName = dbUserName,
                Email = userEmail,
                FullName = client.Name,
                PhoneNumber = client.PhoneNumber,
                CreatedDate = DateTime.Now,
                IsActive = true,
                ClientId = client.Id,
                NetworkId = client.NetworkId,
                MustChangePassword = true
            };

            IdentityResult createResult = await _userManager.CreateAsync(newUser, dbPassword);
            if (!createResult.Succeeded)
            {
                string errors = string.Join(", ", createResult.Errors.Select(e => e.Description));
                throw new InvalidOperationException($"تعذر إنشاء حساب النظام: {errors}");
            }

            await _userManager.AddToRoleAsync(newUser, RoleNames.Client);
        }

        if (!client.NetworkId.HasValue)
        {
            throw new InvalidOperationException("المشترك غير مرتبط بشبكة.");
        }

        int companyNetworkId = await ResolveCompanyNetworkIdAsync(client.NetworkId.Value);
        await _usageChargeService.ChargeUsageIncreaseAsync(
            companyNetworkId,
            managerUserId,
            PricingChargeUnit.PerSubscriber);

        await _subscriberInstallationInvoiceService.CreateInitialSetupInvoiceAsync(client, managerUserId);

        SubscriberInstallationInvoice? draftInvoice = await _context.SubscriberInstallationInvoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i =>
                i.ClientId == client.Id && i.Kind == SubscriberInstallationInvoiceKind.InitialSetup);
        if (draftInvoice != null)
        {
            TempData["Info"] =
                "تم اعتماد المشترك وإنشاء الحساب على سيرفر MikroTik. أكمل إصدار فاتورة التركيب من ملف المشترك.";
        }
    }

    private async Task<int> ResolveCompanyNetworkIdAsync(int networkId)
    {
        int? parentId = await _context.Networks
            .AsNoTracking()
            .Where(n => n.Id == networkId)
            .Select(n => n.ParentNetworkId)
            .FirstOrDefaultAsync();
        return parentId ?? networkId;
    }

    private async Task ApproveClientEditAsync(int clientId, IReadOnlyCollection<int> companyScope, string? payloadJson, string managerUserId)
    {
        ClientApprovalPayload payload = EmployeeApprovalRequestHelper.DeserializePayload<ClientApprovalPayload>(payloadJson)
            ?? throw new InvalidOperationException("بيانات تعديل العميل غير صالحة.");

        Client? client = await _context.Clients
            .AsTracking()
            .FirstOrDefaultAsync(c =>
                c.Id == clientId &&
                c.NetworkId.HasValue &&
                companyScope.Contains(c.NetworkId.Value));
        if (client == null)
        {
            throw new InvalidOperationException("تعذر العثور على العميل المطلوب.");
        }

        string? originalUserName = client.UserName;
        int? previousReceiverId = client.ReceiverId;

        client.Name = payload.Name ?? client.Name;
        if (!string.IsNullOrWhiteSpace(payload.SID))
        {
            client.SID = payload.SID.Trim();
        }
        client.UserName = payload.UserName ?? client.UserName;
        client.PhoneNumber = payload.PhoneNumber ?? client.PhoneNumber;
        client.ResidenceAddress = payload.ResidenceAddress;
        client.Occupation = payload.Occupation;
        client.Workplace = payload.Workplace;
        client.Latitude = payload.Latitude;
        client.Longitude = payload.Longitude;
        client.PowerSource = payload.PowerSource;
        client.SecondaryPowerSource = payload.SecondaryPowerSource;
        client.Building = payload.Building;
        client.Floor = payload.Floor;
        client.Apartment = payload.Apartment;
        client.ReceiverId = payload.ReceiverId;
        ClientVipAssignment.Apply(
            client,
            payload.IsVip,
            payload.VipNote,
            DateTime.Now,
            payload.VipBenefitKind,
            payload.VipDiscountPercent);
        if (!string.IsNullOrWhiteSpace(payload.Password))
        {
            client.Password = payload.Password;
        }

        client.LastUpdated = DateTime.Now;
        await _subscriberInstallationInvoiceService.CreateReceiverUpgradeInvoiceIfNeededAsync(client, previousReceiverId, managerUserId);

        if (client.MikroTikServerId.HasValue)
        {
            if (!string.Equals(originalUserName, client.UserName, StringComparison.Ordinal))
            {
                await _mikroTikService.UpdatePPPoEUserWithOriginalUsername(client, originalUserName ?? string.Empty);
            }
            else
            {
                await _mikroTikService.UpdatePPPoEUser(client);
            }
        }

        ApplicationUser? linkedUser = await _context.Users.FirstOrDefaultAsync(u => u.ClientId == client.Id);
        if (linkedUser != null)
        {
            string? dbUserName = string.IsNullOrWhiteSpace(payload.DbUserName) ? linkedUser.UserName : payload.DbUserName.Trim();
            if (!string.IsNullOrWhiteSpace(dbUserName) && !string.Equals(linkedUser.UserName, dbUserName, StringComparison.Ordinal))
            {
                IdentityResult setUserNameResult = await _userManager.SetUserNameAsync(linkedUser, dbUserName);
                if (!setUserNameResult.Succeeded)
                {
                    string errors = string.Join(", ", setUserNameResult.Errors.Select(e => e.Description));
                    throw new InvalidOperationException($"تعذر تحديث اسم حساب النظام: {errors}");
                }
            }

            if (!string.IsNullOrWhiteSpace(payload.DbPassword))
            {
                if (!ClientPasswordRules.MeetsMinimum(payload.DbPassword.Trim()))
                {
                    throw new InvalidOperationException(
                        ClientPasswordRules.Validate(payload.DbPassword.Trim()).First());
                }

                string token = await _userManager.GeneratePasswordResetTokenAsync(linkedUser);
                IdentityResult resetResult = await _userManager.ResetPasswordAsync(linkedUser, token, payload.DbPassword.Trim());
                if (!resetResult.Succeeded)
                {
                    string errors = string.Join(", ", resetResult.Errors.Select(e => e.Description));
                    throw new InvalidOperationException($"تعذر تحديث كلمة مرور حساب النظام: {errors}");
                }
            }

            linkedUser.FullName = client.Name;
            linkedUser.PhoneNumber = client.PhoneNumber;
            await _userManager.UpdateAsync(linkedUser);
        }
    }
}
