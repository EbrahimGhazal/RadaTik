using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Domain.Clients;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed partial class ClientProvisioningService
{
    public async Task<ClientEditOutcome> UpdateClientAsync(ClientEditRequest request, CancellationToken ct = default)
    {
        Client? existingClient = await Db.Clients
            .FirstOrDefaultAsync(c => c.Id == request.ClientId && c.NetworkId == request.NetworkId, ct);
        if (existingClient == null)
        {
            return ClientEditOutcome.NotFound();
        }

        Client? originalClient = await Db.Clients
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.ClientId && c.NetworkId == request.NetworkId, ct);
        if (originalClient == null)
        {
            return ClientEditOutcome.NotFound();
        }

        ClientEditRequest effectiveRequest = request with
        {
            ApplyMikroTikChanges = request.ApplyMikroTikChanges && !request.IsEmployee
        };

        Client submitted = effectiveRequest.SubmittedClient;
        if (effectiveRequest.IsEmployee)
        {
            ApplyEmployeeEditRestrictions(submitted, originalClient);
        }
        else if (!effectiveRequest.ApplyMikroTikChanges)
        {
            PreserveMikroTikIdentity(submitted, originalClient);
        }
        else if (!string.IsNullOrWhiteSpace(submitted.UserName))
        {
            submitted.UserName = submitted.UserName.Trim();
        }

        // SID غير مُحرَّر من نموذج التعديل — حافظ على القيمة الأصلية قبل التحقق.
        if (string.IsNullOrWhiteSpace(submitted.SID))
        {
            submitted.SID = originalClient.SID;
        }

        bool allowUserNameChange = effectiveRequest.ApplyMikroTikChanges && !effectiveRequest.IsEmployee;
        ClientValidationResult validation = ValidateForEdit(submitted, allowUserNameChange);
        if (!validation.IsValid)
        {
            return ClientEditOutcome.Failed(string.Join(" ", validation.Errors.Values));
        }

        ClientPhoneDuplicateResult phoneDup = await _phoneDuplicates.CheckAsync(
            submitted.PhoneNumber,
            effectiveRequest.NetworkId,
            excludeClientId: effectiveRequest.ClientId,
            ct);
        if (phoneDup.BlocksSave)
        {
            return ClientEditOutcome.Failed(phoneDup.Message ?? "رقم الجوال مستخدم داخل نفس الشركة.");
        }

        if (phoneDup.RequiresOtherCompanyAcknowledgement && !effectiveRequest.AcknowledgeOtherCompanyPhone)
        {
            return ClientEditOutcome.Failed(
                phoneDup.Message ?? "هذا الرقم مسجّل لدى شركة أخرى. أكّد للمتابعة.");
        }

        ClientPhoneDuplicateResult sidDup = await _phoneDuplicates.CheckSidAsync(
            submitted.SID,
            effectiveRequest.NetworkId,
            excludeClientId: effectiveRequest.ClientId,
            ct);
        if (sidDup.BlocksSave)
        {
            return ClientEditOutcome.Failed(sidDup.Message ?? "رقم المشترك مستخدم داخل نفس الشركة.");
        }

        if (sidDup.RequiresOtherCompanyAcknowledgement && !effectiveRequest.AcknowledgeOtherCompanyPhone)
        {
            return ClientEditOutcome.Failed(
                sidDup.Message ?? "هذا الـ SID مسجّل لدى شركة أخرى. أكّد للمتابعة.");
        }

        try
        {
            if (effectiveRequest.IsEmployee)
            {
                return await SubmitEmployeeEditApprovalAsync(effectiveRequest, existingClient, submitted, ct);
            }

            return await ApplyAdministratorEditAsync(
                effectiveRequest,
                existingClient,
                originalClient,
                submitted,
                ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ في تعديل العميل {ClientId}", request.ClientId);
            return ClientEditOutcome.Failed(MikroTikErrorFormatter.Format("خطأ في التعديل", ex));
        }
    }

    private static void ApplyEmployeeEditRestrictions(Client submitted, Client original)
    {
        submitted.UserName = original.UserName;
        submitted.Password = null;
        submitted.ProfileId = original.ProfileId;
        submitted.ProfileName = original.ProfileName;
        submitted.IsActive = original.IsActive;
        submitted.MikroTikServerId = original.MikroTikServerId;
        submitted.AccountExpirationDate = original.AccountExpirationDate;
        submitted.Service = original.Service;
        submitted.Address = original.Address;
        submitted.Uptime = original.Uptime;
        submitted.ConnectionStatus = original.ConnectionStatus;
        submitted.MacAddress = original.MacAddress;
        submitted.Balance = original.Balance;
        submitted.ServiceStartDate = original.ServiceStartDate;
        submitted.ServiceEndDate = original.ServiceEndDate;
        submitted.NextBillingDate = original.NextBillingDate;
        submitted.VipBenefitKind = original.VipBenefitKind;
        submitted.VipDiscountPercent = original.VipDiscountPercent;
    }

    private static void PreserveMikroTikIdentity(Client submitted, Client original)
    {
        submitted.UserName = original.UserName;
        submitted.Password = null;
        submitted.MikroTikServerId = original.MikroTikServerId;
        submitted.ProfileId = original.ProfileId;
        submitted.ProfileName = original.ProfileName;
        submitted.Service = original.Service;
        submitted.Address = original.Address;
        submitted.IsActive = original.IsActive;
        submitted.Uptime = original.Uptime;
        submitted.ConnectionStatus = original.ConnectionStatus;
        submitted.MacAddress = original.MacAddress;
        submitted.AccountExpirationDate = original.AccountExpirationDate;
    }

    private async Task<ClientEditOutcome> SubmitEmployeeEditApprovalAsync(
        ClientEditRequest request,
        Client existingClient,
        Client submitted,
        CancellationToken ct)
    {
        // الموظف لا يغيّر اعتمادات MikroTik/البوابة — لا نضخّم طلب الموافقة بها.
        ClientApprovalPayload payload = new()
        {
            Name = submitted.Name,
            SID = string.IsNullOrWhiteSpace(submitted.SID) ? null : submitted.SID.Trim(),
            PhoneNumber = submitted.PhoneNumber,
            ResidenceAddress = submitted.ResidenceAddress,
            Occupation = submitted.Occupation,
            Workplace = submitted.Workplace,
            Latitude = submitted.Latitude,
            Longitude = submitted.Longitude,
            PowerSource = submitted.PowerSource,
            SecondaryPowerSource = submitted.SecondaryPowerSource,
            Building = submitted.Building,
            Floor = submitted.Floor,
            Apartment = submitted.Apartment,
            ReceiverId = submitted.ReceiverId,
            IsVip = submitted.IsVip,
            VipNote = string.IsNullOrWhiteSpace(submitted.VipNote) ? null : submitted.VipNote
        };

        string? requestNotes = EmployeeApprovalRequestHelper.BuildClientEdit(existingClient.Id, payload);
        if (string.IsNullOrWhiteSpace(requestNotes))
        {
            return ClientEditOutcome.Failed("تعذر إنشاء طلب الموافقة: حجم البيانات كبير جداً.");
        }

        await _approvalRequests.CreatePendingAsync(
            request.NetworkId,
            request.ActorUserId,
            FeatureKeys.Clients,
            requestNotes,
            0m,
            ct);

        return ClientEditOutcome.EmployeePending("تم إرسال تعديل العميل كطلب موافقة لمدير الشركة.");
    }

    private async Task<ClientEditOutcome> ApplyAdministratorEditAsync(
        ClientEditRequest request,
        Client existingClient,
        Client originalClient,
        Client submitted,
        CancellationToken ct)
    {
        Profile? profile = await Db.Profiles.FindAsync([submitted.ProfileId], ct);
        if (profile == null)
        {
            throw new InvalidOperationException("البروفايل المحدد غير موجود");
        }

        if (request.ApplyMikroTikChanges)
        {
            int? selectedServerId = submitted.MikroTikServerId ?? originalClient.MikroTikServerId;
            if (selectedServerId is not int serverId || profile.MikroTikServerId != serverId)
            {
                throw new InvalidOperationException("السرعة المحددة غير موجودة على خادم MikroTik لهذا المشترك.");
            }

            bool keepingCurrentProfile = originalClient.ProfileId == profile.Id
                && originalClient.MikroTikServerId == serverId;
            if (!profile.IsActive && !keepingCurrentProfile)
            {
                throw new InvalidOperationException("السرعة المحددة غير مفعّلة.");
            }

            if (!profile.IsVisibleToSubscriber && !keepingCurrentProfile)
            {
                throw new InvalidOperationException("هذه السرعة غير مسموح عرضها من مدير الشركة.");
            }
        }

        existingClient.Name = submitted.Name;
        if (!string.IsNullOrWhiteSpace(submitted.SID))
        {
            existingClient.SID = submitted.SID.Trim();
        }

        existingClient.UserName = submitted.UserName;
        existingClient.PhoneNumber = submitted.PhoneNumber;
        existingClient.ProfileId = submitted.ProfileId;
        existingClient.ProfileName = profile.Name;
        // اربط كيان البروفايل صراحةً حتى لا تبقى ملاحة قديمة تؤثر على مزامنة MikroTik.
        existingClient.Profile = profile;
        existingClient.ReceiverId = submitted.ReceiverId;
        existingClient.MikroTikServerId = submitted.MikroTikServerId;
        existingClient.ResidenceAddress = submitted.ResidenceAddress;
        existingClient.Occupation = string.IsNullOrWhiteSpace(submitted.Occupation) ? null : submitted.Occupation.Trim();
        existingClient.Workplace = string.IsNullOrWhiteSpace(submitted.Workplace) ? null : submitted.Workplace.Trim();
        existingClient.Latitude = submitted.Latitude;
        existingClient.Longitude = submitted.Longitude;
        existingClient.PowerSource = string.IsNullOrWhiteSpace(submitted.PowerSource) ? null : submitted.PowerSource.Trim();
        existingClient.SecondaryPowerSource = string.IsNullOrWhiteSpace(submitted.SecondaryPowerSource)
            ? null
            : submitted.SecondaryPowerSource.Trim();
        existingClient.Building = string.IsNullOrWhiteSpace(submitted.Building) ? null : submitted.Building.Trim();
        existingClient.Floor = string.IsNullOrWhiteSpace(submitted.Floor) ? null : submitted.Floor.Trim();
        existingClient.Apartment = string.IsNullOrWhiteSpace(submitted.Apartment) ? null : submitted.Apartment.Trim();
        existingClient.AccountCurrency = submitted.AccountCurrency;
        // نموذج التعديل لا يحرّر تواريخ الاشتراك/التجديد — لا تُمسَح عند غيابها في POST.
        existingClient.ServiceStartDate = submitted.ServiceStartDate ?? originalClient.ServiceStartDate;
        existingClient.AccountExpirationDate =
            submitted.AccountExpirationDate ?? originalClient.AccountExpirationDate;
        // LastRenewalDate يُحدَّث فقط من مسارات التجديد، وليس من Edit.
        ClientVipAssignment.Apply(
            existingClient,
            submitted.IsVip,
            submitted.VipNote,
            DateTime.Now,
            submitted.VipBenefitKind,
            submitted.VipDiscountPercent);
        existingClient.LastUpdated = DateTime.Now;
        existingClient.NetworkId = request.NetworkId;

        if (!string.IsNullOrWhiteSpace(submitted.Password))
        {
            existingClient.Password = submitted.Password;
        }

        existingClient.IsActive = submitted.IsActive;
        existingClient.Service = submitted.Service;
        existingClient.Address = submitted.Address;
        existingClient.ConnectionStatus = ClientProvisioningRules.ConnectionStatusFor(submitted.IsActive);

        bool profileChanged = originalClient.ProfileId != existingClient.ProfileId
            || !string.Equals(
                originalClient.ProfileName?.Trim(),
                existingClient.ProfileName?.Trim(),
                StringComparison.OrdinalIgnoreCase);

        if (request.ApplyMikroTikChanges)
        {
            await PushEditedClientToMikroTikAsync(existingClient, originalClient, profileChanged, ct);
        }
        else
        {
            await Db.SaveChangesAsync(ct);
        }

        await UpdateLinkedIdentityUserAsync(existingClient, request, ct);

        return ClientEditOutcome.Success(request.ApplyMikroTikChanges
            ? "تم تعديل بيانات العميل بنجاح في قاعدة البيانات والمايكروتك"
            : "تم تعديل بيانات العميل في قاعدة البيانات دون تغيير إعدادات MikroTik");
    }

    private async Task PushEditedClientToMikroTikAsync(
        Client existingClient,
        Client originalClient,
        bool profileChanged,
        CancellationToken ct)
    {
        int? originalServerId = originalClient.MikroTikServerId;
        int? newServerId = existingClient.MikroTikServerId;
        string? originalUserName = originalClient.UserName;
        bool userNameChanged = !string.Equals(originalClient.UserName, existingClient.UserName, StringComparison.Ordinal);

        if (originalServerId.HasValue && newServerId.HasValue && originalServerId.Value != newServerId.Value)
        {
            bool existsOnNewServer = await _mikroTik.CheckUserExists(existingClient.UserName!, newServerId.Value);
            if (!existsOnNewServer)
            {
                await _mikroTik.AddPPPoEUser(existingClient, ct);
            }
            else
            {
                await _mikroTik.UpdatePPPoEUser(existingClient);
            }

            await Db.SaveChangesAsync(ct);
            if (!string.IsNullOrEmpty(originalUserName))
            {
                await _mikroTik.DeletePPPoEUser(originalUserName, originalServerId.Value);
            }

            return;
        }

        if (ClientProvisioningRules.ShouldProvisionOnMikroTik(existingClient.MikroTikServerId))
        {
            if (userNameChanged)
            {
                await _mikroTik.UpdatePPPoEUserWithOriginalUsername(
                    existingClient,
                    originalUserName ?? string.Empty);
            }
            else
            {
                await _mikroTik.UpdatePPPoEUser(existingClient);
            }

            // تغيير الاسم أو البروفايل لا ينعكس على الجلسة الحالية حتى يُعاد الاتصال.
            if (userNameChanged && !string.IsNullOrWhiteSpace(originalUserName))
            {
                await DisconnectAfterEditAsync(existingClient.MikroTikServerId.Value, originalUserName);
            }

            if (profileChanged && !string.IsNullOrWhiteSpace(existingClient.UserName)
                && !string.Equals(existingClient.UserName, originalUserName, StringComparison.Ordinal))
            {
                await DisconnectAfterEditAsync(existingClient.MikroTikServerId.Value, existingClient.UserName!);
            }
            else if (profileChanged && !string.IsNullOrWhiteSpace(existingClient.UserName) && !userNameChanged)
            {
                await DisconnectAfterEditAsync(existingClient.MikroTikServerId.Value, existingClient.UserName!);
            }
        }

        await Db.SaveChangesAsync(ct);
    }

    private async Task DisconnectAfterEditAsync(int serverId, string userName)
    {
        try
        {
            await _mikroTik.DisconnectActiveUser(serverId, userName);
        }
        catch (Exception ex)
        {
            _logger.LogInformation(
                ex,
                "لا توجد جلسة نشطة لقطعها بعد تعديل {UserName} (هذا طبيعي إن كان غير متصل)",
                userName);
        }
    }

    private async Task UpdateLinkedIdentityUserAsync(
        Client existingClient,
        ClientEditRequest request,
        CancellationToken ct)
    {
        ApplicationUser? linkedUser = await Db.Users
            .FirstOrDefaultAsync(u => u.ClientId == existingClient.Id, ct);

        string portalUserName = string.IsNullOrWhiteSpace(request.DbUserName)
            ? (existingClient.UserName ?? string.Empty).Trim()
            : request.DbUserName.Trim();
        if (!ClientPasswordRules.TryResolvePortalPassword(
                request.DbPassword,
                existingClient.Password,
                out string portalPassword,
                out string portalPasswordError))
        {
            if (linkedUser == null)
            {
                _logger.LogWarning(
                    "لم يُنشأ حساب بوابة للمشترك {UserName}: {Error}",
                    existingClient.UserName,
                    portalPasswordError);
            }

            portalPassword = string.Empty;
        }

        if (linkedUser == null)
        {
            if (string.IsNullOrWhiteSpace(portalUserName) || string.IsNullOrEmpty(portalPassword))
            {
                return;
            }

            string userEmail = portalUserName.Contains('@', StringComparison.Ordinal)
                ? portalUserName
                : $"{portalUserName}@radatik.local";

            linkedUser = new ApplicationUser
            {
                UserName = portalUserName,
                Email = userEmail,
                FullName = existingClient.Name,
                PhoneNumber = existingClient.PhoneNumber,
                CreatedDate = DateTime.Now,
                IsActive = existingClient.IsActive,
                ClientId = existingClient.Id,
                NetworkId = existingClient.NetworkId,
                MustChangePassword = false
            };

            IdentityResult createResult = await _userManager.CreateAsync(linkedUser, portalPassword);
            if (!createResult.Succeeded)
            {
                _logger.LogWarning(
                    "فشل إنشاء حساب النظام للمشترك {UserName}: {Errors}",
                    portalUserName,
                    string.Join(", ", createResult.Errors.Select(e => e.Description)));
                return;
            }

            await _userManager.AddToRoleAsync(linkedUser, "Client");
            return;
        }

        if (!string.IsNullOrWhiteSpace(portalUserName) &&
            !string.Equals(linkedUser.UserName, portalUserName, StringComparison.Ordinal))
        {
            IdentityResult setUserNameResult = await _userManager.SetUserNameAsync(linkedUser, portalUserName);
            if (!setUserNameResult.Succeeded)
            {
                _logger.LogWarning(
                    "فشل تحديث اسم المستخدم في النظام: {Errors}",
                    string.Join(", ", setUserNameResult.Errors.Select(e => e.Description)));
            }
        }

        if (!string.IsNullOrWhiteSpace(request.DbPassword))
        {
            if (!ClientPasswordRules.MeetsMinimum(request.DbPassword.Trim()))
            {
                _logger.LogWarning(
                    "لم تُحدَّث كلمة مرور البوابة للمشترك {UserName}: {Error}",
                    existingClient.UserName,
                    ClientPasswordRules.Validate(request.DbPassword.Trim()).First());
            }
            else
            {
                string token = await _userManager.GeneratePasswordResetTokenAsync(linkedUser);
                IdentityResult resetResult = await _userManager.ResetPasswordAsync(
                    linkedUser,
                    token,
                    request.DbPassword.Trim());
                if (!resetResult.Succeeded)
                {
                    _logger.LogWarning(
                        "فشل تحديث كلمة المرور في النظام: {Errors}",
                        string.Join(", ", resetResult.Errors.Select(e => e.Description)));
                }
                else
                {
                    linkedUser.MustChangePassword = false;
                }
            }
        }

        linkedUser.FullName = existingClient.Name;
        linkedUser.PhoneNumber = existingClient.PhoneNumber;
        if (!request.IsEmployee)
        {
            linkedUser.IsActive = existingClient.IsActive;
        }

        await _userManager.UpdateAsync(linkedUser);
    }
}
