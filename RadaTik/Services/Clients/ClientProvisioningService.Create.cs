using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Constants;
using RadaTik.Domain.Clients;
using RadaTik.Domain.Common;
using RadaTik.Domain.ValueObjects;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.Approvals;
using RadaTik.Services.PriceOffers;
using RadaTik.Services.PricingPolicies;

namespace RadaTik.Services.Clients;

public sealed partial class ClientProvisioningService
{
    public ClientValidationResult ValidateForCreate(Client client)
    {
        ClientValidationResult result = ClientValidationResult.Ok();

        if (string.IsNullOrWhiteSpace(client.Name))
        {
            result.Add("Name", "الاسم مطلوب");
        }

        ServiceResult<PppoeUsername> userName = PppoeUsername.TryCreate(client.UserName);
        if (!userName.IsSuccess)
        {
            result.Add("UserName", userName.ErrorMessage ?? "اسم المستخدم غير صالح");
        }
        else
        {
            client.UserName = userName.Value!.Value;
        }

        if (string.IsNullOrWhiteSpace(client.Password))
        {
            result.Add("Password", "كلمة المرور مطلوبة");
        }

        if (client.ProfileId <= 0)
        {
            result.Add("ProfileId", "البروفايل مطلوب");
        }

        if (!client.MikroTikServerId.HasValue)
        {
            result.Add("MikroTikServerId", "يجب اختيار خادم المايكروتك");
        }

        ServiceResult<PhoneNumber> phone = PhoneNumber.TryCreate(client.PhoneNumber);
        if (!phone.IsSuccess)
        {
            result.Add("PhoneNumber", phone.ErrorMessage ?? "رقم الهاتف غير صالح");
        }
        else
        {
            client.PhoneNumber = phone.Value!.Value;
        }

        if (string.IsNullOrWhiteSpace(client.SID))
        {
            client.SID = SubscriberSid.GenerateNew();
        }
        else
        {
            ServiceResult<SubscriberSid> sid = SubscriberSid.TryCreate(client.SID);
            if (!sid.IsSuccess)
            {
                result.Add("SID", sid.ErrorMessage ?? "رقم المشترك غير صالح");
            }
            else
            {
                client.SID = sid.Value!.Value;
            }
        }

        return result;
    }

    public ClientValidationResult ValidateForEdit(Client client, bool allowUserNameChange)
    {
        ClientValidationResult result = ClientValidationResult.Ok();

        if (string.IsNullOrWhiteSpace(client.Name))
        {
            result.Add("Name", "الاسم مطلوب");
        }

        if (allowUserNameChange)
        {
            ServiceResult<PppoeUsername> userName = PppoeUsername.TryCreate(client.UserName);
            if (!userName.IsSuccess)
            {
                result.Add("UserName", userName.ErrorMessage ?? "اسم المستخدم غير صالح");
            }
            else
            {
                client.UserName = userName.Value!.Value;
            }
        }

        ServiceResult<PhoneNumber> phone = PhoneNumber.TryCreate(client.PhoneNumber);
        if (!phone.IsSuccess)
        {
            result.Add("PhoneNumber", phone.ErrorMessage ?? "رقم الهاتف غير صالح");
        }
        else
        {
            client.PhoneNumber = phone.Value!.Value;
        }

        if (!string.IsNullOrWhiteSpace(client.SID))
        {
            ServiceResult<SubscriberSid> sid = SubscriberSid.TryCreate(client.SID);
            if (!sid.IsSuccess)
            {
                result.Add("SID", sid.ErrorMessage ?? "رقم المشترك غير صالح");
            }
            else
            {
                client.SID = sid.Value!.Value;
            }
        }

        return result;
    }

    public async Task<ClientCreateOutcome> CreateClientAsync(ClientCreateRequest request, CancellationToken ct = default)
    {
        ClientValidationResult validation = ValidateForCreate(request.Client);
        if (!validation.IsValid)
        {
            return ClientCreateOutcome.Validation(validation.Errors);
        }

        ClientPhoneDuplicateResult phoneDup = await _phoneDuplicates.CheckAsync(
            request.Client.PhoneNumber,
            request.NetworkId,
            excludeClientId: null,
            ct);
        if (phoneDup.BlocksSave)
        {
            validation.Add("PhoneNumber", phoneDup.Message ?? "رقم الجوال مستخدم داخل نفس الشركة.");
            return ClientCreateOutcome.Validation(validation.Errors);
        }

        if (phoneDup.RequiresOtherCompanyAcknowledgement && !request.AcknowledgeOtherCompanyPhone)
        {
            validation.Add(
                "PhoneNumber",
                phoneDup.Message ?? "هذا الرقم مسجّل لدى شركة أخرى. أكّد للمتابعة.");
            validation.Add("AcknowledgeOtherCompanyPhone", "يلزم التأكيد للمتابعة.");
            return ClientCreateOutcome.Validation(validation.Errors);
        }

        ClientPhoneDuplicateResult sidDup = await _phoneDuplicates.CheckSidAsync(
            request.Client.SID,
            request.NetworkId,
            excludeClientId: null,
            ct);
        if (sidDup.BlocksSave)
        {
            validation.Add("SID", sidDup.Message ?? "رقم المشترك مستخدم داخل نفس الشركة.");
            return ClientCreateOutcome.Validation(validation.Errors);
        }

        if (sidDup.RequiresOtherCompanyAcknowledgement && !request.AcknowledgeOtherCompanyPhone)
        {
            validation.Add("SID", sidDup.Message ?? "هذا الـ SID مسجّل لدى شركة أخرى. أكّد للمتابعة.");
            validation.Add("AcknowledgeOtherCompanyPhone", "يلزم التأكيد للمتابعة.");
            return ClientCreateOutcome.Validation(validation.Errors);
        }

        if (request.IsEmployee)
        {
            return await CreateAsEmployeePendingAsync(request, ct);
        }

        return await CreateAsAdministratorAsync(request, ct);
    }

    private async Task<ClientCreateOutcome> CreateAsEmployeePendingAsync(ClientCreateRequest request, CancellationToken ct)
    {
        Client client = request.Client;
        Profile? profile = await Db.Profiles
            .FirstOrDefaultAsync(p => p.Id == client.ProfileId && p.NetworkId == request.NetworkId, ct);
        if (profile == null)
        {
            return ClientCreateOutcome.Validation(new Dictionary<string, string>
            {
                ["ProfileId"] = "البروفايل المحدد غير موجود في هذه الشبكة"
            });
        }

        client.ReceiverId = ClientProvisioningRules.NormalizeReceiverId(client.ReceiverId);

        if (!ClientPasswordRules.TryResolvePortalPassword(
                request.DbPassword,
                client.Password,
                out _,
                out string pendingPortalPasswordError))
        {
            return ClientCreateOutcome.Validation(new Dictionary<string, string>
            {
                ["DbPassword"] = pendingPortalPasswordError
            });
        }

        client.ProfileName = profile.Name;
        client.NetworkId = request.NetworkId;
        client.CreatedDate = DateTime.Now;
        client.LastUpdated = DateTime.Now;
        client.IsActive = false;
        client.ConnectionStatus = EmployeeApprovalStates.PendingClientConnectionStatus;
        await ApplyDefaultOrUnifiedExpirationAsync(client, request.NetworkId, ct);
        client.ServiceStartDate ??= DateTime.Now.Date;
        client.LastRenewalDate = DateTime.Now.Date;
        client.VipBenefitKind = ClientVipBenefitKind.None;
        client.VipDiscountPercent = 0m;
        ClientVipAssignment.NormalizeNew(client, DateTime.Now);

        Db.Clients.Add(client);
        await Db.SaveChangesAsync(ct);
        await _erpCustomers.EnsureForClientAsync(client, request.ActorUserId, ct);

        string requestNotes = EmployeeApprovalRequestHelper.BuildClientCreate(
            client.Id,
            request.DbUserName,
            request.DbPassword);
        decimal expectedCharge = await ResolveExpectedClientCreateChargeAsync(request.NetworkId, ct);
        await _approvalRequests.CreatePendingAsync(
            request.NetworkId,
            request.ActorUserId,
            FeatureKeys.Clients,
            requestNotes,
            expectedCharge,
            ct);

        return ClientCreateOutcome.EmployeePending(
            "تم تسجيل إضافة المشترك كطلب موافقة. يُنشأ الحساب على النظام وسيرفر MikroTik بعد اعتماد مدير الشركة.");
    }

    private async Task<ClientCreateOutcome> CreateAsAdministratorAsync(ClientCreateRequest request, CancellationToken ct)
    {
        Client client = request.Client;
        bool mikroTikSuccess = false;
        IDbContextTransaction? transaction = null;

        try
        {
            _logger.LogInformation("بدء إضافة عميل جديد: {UserName}", client.UserName);

            client.NetworkId = request.NetworkId;

            if (!ClientPasswordRules.TryResolvePortalPassword(
                    request.DbPassword,
                    client.Password,
                    out _,
                    out string earlyPortalPasswordError))
            {
                throw new InvalidOperationException(earlyPortalPasswordError);
            }

            Network? selectedNetwork = await Db.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == request.NetworkId, ct);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? request.NetworkId;

            UsageImportChargeEstimate clientChargeEstimate = await _usageChargeService.EstimateImportChargeAsync(
                companyNetworkId,
                PricingChargeUnit.PerSubscriber,
                1);
            decimal requiredAmount = clientChargeEstimate.RequiredAmountSyp;
            if (requiredAmount > 0m && clientChargeEstimate.WalletBalance < requiredAmount)
            {
                throw new InvalidOperationException(
                    $"رصيد محفظة الشركة غير كافٍ لإضافة عميل جديد. المطلوب {requiredAmount:N2} ل.س.ج والرصيد الحالي {clientChargeEstimate.WalletBalance:N2} ل.س.ج.");
            }

            ApplicationUser? existingUser = await _userManager.FindByNameAsync(client.UserName!);
            if (existingUser != null)
            {
                bool clientMissing = !existingUser.ClientId.HasValue
                    || !await Db.Clients.AsNoTracking()
                        .AnyAsync(c => c.Id == existingUser.ClientId.Value, ct);
                IList<string> roles = await _userManager.GetRolesAsync(existingUser);
                bool hasNonClientRole = roles.Any(role =>
                    !string.Equals(role, RoleNames.Client, StringComparison.OrdinalIgnoreCase));

                if (!clientMissing || hasNonClientRole)
                {
                    throw new InvalidOperationException("اسم المستخدم موجود مسبقاً في النظام");
                }

                IdentityResult deleteOrphan = await _userManager.DeleteAsync(existingUser);
                if (!deleteOrphan.Succeeded)
                {
                    throw new InvalidOperationException("اسم المستخدم موجود مسبقاً في النظام");
                }
            }

            Profile? profile = await Db.Profiles
                .FirstOrDefaultAsync(p => p.Id == client.ProfileId && p.NetworkId == request.NetworkId, ct);
            if (profile == null)
            {
                throw new InvalidOperationException("البروفايل المحدد غير موجود في هذه الشبكة");
            }

            client.ProfileName = profile.Name;
            client.Profile = profile;
            client.ReceiverId = ClientProvisioningRules.NormalizeReceiverId(client.ReceiverId);

            // MikroTik قبل معاملة SQL: لا نبقي اتصال قاعدة البيانات محتجزاً أثناء انتظار الراوتر.
            if (ClientProvisioningRules.ShouldProvisionOnMikroTik(client.MikroTikServerId))
            {
                await _mikroTik.AddPPPoEUser(client, ct);
                mikroTikSuccess = true;
            }

            client.CreatedDate = DateTime.Now;
            client.LastUpdated = DateTime.Now;
            client.ConnectionStatus = ClientProvisioningRules.ConnectionStatusFor(client.IsActive);
            await ApplyDefaultOrUnifiedExpirationAsync(client, request.NetworkId, ct);
            client.ServiceStartDate ??= DateTime.Now.Date;
            client.LastRenewalDate = DateTime.Now.Date;
            ClientVipAssignment.NormalizeNew(client, DateTime.Now);

            transaction = await Db.Database.BeginTransactionAsync(ct);

            try
            {
                Db.Clients.Add(client);
                await Db.SaveChangesAsync(ct);
                await _erpCustomers.EnsureForClientAsync(client, request.ActorUserId, ct);
            }
            catch (DbUpdateException dbEx)
            {
                throw new InvalidOperationException(
                    $"فشل حفظ البيانات في قاعدة البيانات: {dbEx.InnerException?.Message ?? dbEx.Message}",
                    dbEx);
            }

            string normalizedDbUserName = string.IsNullOrWhiteSpace(request.DbUserName)
                ? client.UserName!
                : request.DbUserName.Trim();
            if (!ClientPasswordRules.TryResolvePortalPassword(
                    request.DbPassword,
                    client.Password,
                    out string normalizedDbPassword,
                    out string portalPasswordError))
            {
                throw new InvalidOperationException(portalPasswordError);
            }

            string userEmail = normalizedDbUserName.Contains('@')
                ? normalizedDbUserName
                : $"{normalizedDbUserName}@radatik.local";

            ApplicationUser newUser = new()
            {
                UserName = normalizedDbUserName,
                Email = userEmail,
                FullName = client.Name,
                PhoneNumber = client.PhoneNumber,
                CreatedDate = DateTime.Now,
                IsActive = client.IsActive,
                ClientId = client.Id,
                NetworkId = request.NetworkId,
                MustChangePassword = true
            };

            try
            {
                IdentityResult createResult = await _userManager.CreateAsync(newUser, normalizedDbPassword);
                if (!createResult.Succeeded)
                {
                    string errors = string.Join(", ", createResult.Errors.Select(e => e.Description));
                    throw new InvalidOperationException($"فشل إنشاء حساب المستخدم: {errors}");
                }

                await _userManager.AddToRoleAsync(newUser, "Client");
            }
            catch (Exception userEx)
            {
                Db.Clients.Remove(client);
                await Db.SaveChangesAsync(ct);
                throw new InvalidOperationException($"فشل إنشاء حساب المستخدم: {userEx.Message}", userEx);
            }

            await transaction.CommitAsync(ct);
            await transaction.DisposeAsync();
            transaction = null;

            await _usageChargeService.ChargeUsageIncreaseAsync(
                companyNetworkId,
                request.ActorUserId,
                PricingChargeUnit.PerSubscriber);

            string successMessage =
                "تم إضافة العميل بنجاح في قاعدة البيانات والمايكروتك وإنشاء حساب له في النظام";

            try
            {
                PriceOfferOperationResult offerResult = await _priceOffers.TryApplyActiveNewSubscriberOfferAsync(
                    client.Id,
                    request.NetworkId,
                    request.ActorUserId,
                    ct);
                if (offerResult.Success)
                {
                    successMessage += " · " + offerResult.Message;
                }
            }
            catch (Exception offerEx)
            {
                _logger.LogWarning(
                    offerEx,
                    "تعذر تطبيق عرض الاشتراك الجديد تلقائياً على العميل {ClientId}",
                    client.Id);
            }

            return ClientCreateOutcome.Success(successMessage);
        }
        catch (Exception ex)
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.RollbackAsync(ct);
                }
                catch (Exception rollbackEx)
                {
                    _logger.LogDebug(rollbackEx, "تعذر التراجع عن معاملة إضافة العميل");
                }

                await transaction.DisposeAsync();
            }

            // تنظيف MikroTik مرة واحدة فقط عند فشل المسار بعد نجاح الإضافة على الراوتر.
            if (ClientProvisioningRules.ShouldCleanupMikroTikOnFailure(mikroTikSuccess))
            {
                await TryCleanupMikroTikUserAsync(client);
            }

            _logger.LogError(ex, "فشل إضافة العميل {UserName}", client.UserName);
            return ClientCreateOutcome.Failed(
                MikroTikErrorFormatter.Format("خطأ في الإضافة", ex.Message));
        }
    }

    private async Task TryCleanupMikroTikUserAsync(Client client)
    {
        if (!client.MikroTikServerId.HasValue || string.IsNullOrEmpty(client.UserName))
        {
            return;
        }

        try
        {
            await _mikroTik.DeletePPPoEUser(client.UserName, client.MikroTikServerId.Value);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "فشل تنظيف المستخدم {UserName} من المايكروتك", client.UserName);
        }
    }

    private async Task<decimal> ResolveExpectedClientCreateChargeAsync(int selectedNetworkId, CancellationToken ct)
    {
        try
        {
            Network? selectedNetwork = await Db.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == selectedNetworkId, ct);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;

            UsageImportChargeEstimate estimate = await _usageChargeService.EstimateImportChargeAsync(
                companyNetworkId,
                PricingChargeUnit.PerSubscriber,
                1);
            return estimate.RequiredAmountSyp;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "تعذر تقدير رسوم إنشاء العميل للشبكة {NetworkId}", selectedNetworkId);
            return 0m;
        }
    }
}
