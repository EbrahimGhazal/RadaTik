using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.Payments.Channels;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Services.Payments;

public sealed class ClientPaymentIntentService(
    ApplicationDbContext context,
    ISmartPaySettingsService smartPaySettings,
    IPaymentChannelResolver paymentChannels,
    IRequestNotificationService requestNotifications,
    IClientVipPolicyService vipPolicy)
    : ApplicationServiceBase(context), IClientPaymentIntentService
{
    public async Task<bool> IsEnabledForClientNetworkAsync(int networkId, CancellationToken ct = default)
    {
        SmartPayCompanyOptions options = await smartPaySettings.GetOptionsForNetworkAsync(networkId, ct);
        return options.Enabled;
    }

    public async Task<SmartPayCheckoutViewModel> BuildCheckoutFormAsync(
        Client client,
        int networkId,
        CancellationToken ct = default)
    {
        SmartPayCompanyOptions options = await smartPaySettings.GetOptionsForNetworkAsync(networkId, ct);
        Client pricedClient = client;
        if (client.Profile == null)
        {
            Client? reloaded = await Db.Clients
                .AsNoTracking()
                .Include(c => c.Profile)
                .FirstOrDefaultAsync(c => c.Id == client.Id, ct);
            if (reloaded != null)
            {
                pricedClient = reloaded;
            }
        }

        (decimal basePrice, decimal vatAmount, decimal cycleTotal) =
            await vipPolicy.ApplyMonthlyPriceAsync(pricedClient, ct);
        bool hasPrice = cycleTotal > 0m;
        int companyNetworkId = options.CompanyNetworkId > 0
            ? options.CompanyNetworkId
            : (await smartPaySettings.ResolveCompanyNetworkIdAsync(networkId, ct) ?? networkId);
        string fixedCode = SmartPaySubscriberCode.Build(
            companyNetworkId,
            pricedClient.PhoneNumber,
            pricedClient.Id);

        string? note = hasPrice
            ? $"المبلغ ثابت لدورة واحدة: {cycleTotal:N0} ل.س" +
              (vatAmount > 0 ? $" (الباقة {basePrice:N0} + ضريبة {vatAmount:N0})" : $" (الباقة {basePrice:N0})") +
              "."
            : "لا يوجد سعر باقة محدد؛ تواصل مع الإدارة.";

        DateTime now = DateTime.Now;
        List<ClientPaymentIntent> openIntents = await Db.ClientPaymentIntents.AsNoTracking()
            .Where(i =>
                i.ClientId == pricedClient.Id &&
                i.ExpiresAt > now &&
                (i.Status == ClientPaymentIntentStatus.PendingCheckout ||
                 i.Status == ClientPaymentIntentStatus.AwaitingReview))
            .OrderByDescending(i => i.Id)
            .ToListAsync(ct);

        int? openSubscriptionId = openIntents
            .Where(i => SmartPayFlowHelper.MatchesFlow(i.Purpose, SmartPayFlow.Subscription))
            .Select(i => (int?)i.Id)
            .FirstOrDefault();
        int? openWalletId = openIntents
            .Where(i => SmartPayFlowHelper.MatchesFlow(i.Purpose, SmartPayFlow.WalletTopUp))
            .Select(i => (int?)i.Id)
            .FirstOrDefault();

        return new SmartPayCheckoutViewModel
        {
            ClientId = client.Id,
            WalletBalance = pricedClient.Balance,
            Amount = hasPrice ? cycleTotal : 0m,
            WalletTopUpAmount = hasPrice ? cycleTotal : 0m,
            SuggestedCycleAmount = cycleTotal,
            SuggestedBasePrice = basePrice,
            SuggestedVatAmount = vatAmount,
            HasValidSuggestedPrice = hasPrice,
            SuggestedPriceNote = note,
            FixedPayCode = fixedCode,
            OpenSubscriptionIntentId = openSubscriptionId,
            OpenWalletTopUpIntentId = openWalletId,
            FeatureEnabled = options.Enabled,
            AllocationPolicy = options.AllocationPolicy,
            IntentTtlMinutes = options.IntentTtlMinutes,
            CollectionPointOptions = await BuildCollectionPointOptionsAsync(
                networkId, pricedClient.Latitude, pricedClient.Longitude, ct),
            CompanyManagerShamCashQrCodePath = await ResolveCompanyManagerQrAsync(networkId, ct)
        };
    }

    public async Task<SmartPayServiceResult> CreateIntentAsync(
        CreateSmartPayIntentCommand command,
        CancellationToken ct = default)
    {
        SmartPayCompanyOptions options = await smartPaySettings.GetOptionsForNetworkAsync(command.NetworkId, ct);
        if (!options.Enabled)
        {
            return SmartPayServiceResult.Fail("دفع شام كاش الذكي غير مفعّل حالياً.");
        }

        Client? priced = command.Client;
        if (priced.Profile == null)
        {
            priced = await Db.Clients.AsNoTracking()
                .Include(c => c.Profile)
                .FirstOrDefaultAsync(c => c.Id == command.Client.Id, ct) ?? command.Client;
        }

        SmartPayFlow flow = command.Flow == SmartPayFlow.WalletTopUp
            ? SmartPayFlow.WalletTopUp
            : SmartPayFlow.Subscription;

        (_, _, decimal cycleTotal) = await vipPolicy.ApplyMonthlyPriceAsync(priced, ct);
        Dictionary<string, string> fieldErrors = new();
        decimal expectedAmount;

        if (flow == SmartPayFlow.WalletTopUp)
        {
            if (command.Amount <= 0m)
            {
                fieldErrors[nameof(SmartPayCheckoutViewModel.WalletTopUpAmount)] =
                    "أدخل مبلغاً أكبر من صفر لشحن المحفظة.";
                expectedAmount = 0m;
            }
            else
            {
                expectedAmount = Math.Round(command.Amount, 2, MidpointRounding.AwayFromZero);
            }
        }
        else
        {
            if (cycleTotal <= 0m)
            {
                return SmartPayServiceResult.Fail(
                    "لا يوجد سعر باقة محدد لحسابك. تواصل مع الإدارة.",
                    redisplay: await BuildCheckoutFormAsync(command.Client, command.NetworkId, ct));
            }

            expectedAmount = Math.Round(cycleTotal, 2, MidpointRounding.AwayFromZero);
        }

        ClientWalletTopUpRecipientTarget recipient = command.RecipientTarget;
        int? cpId = command.TargetCollectionPointAccountId;

        // الافتراضي البسيط: مكتب الشركة
        if (recipient != ClientWalletTopUpRecipientTarget.CollectionPoint)
        {
            recipient = ClientWalletTopUpRecipientTarget.CompanyManager;
            cpId = null;
        }
        else
        {
            bool hasCp = await ClientPortalCollectionPointSelector.HasAnyEligibleAsync(Db, command.NetworkId);
            if (!hasCp)
            {
                fieldErrors[nameof(SmartPayCheckoutViewModel.RecipientTarget)] =
                    "لا توجد نقطة تحصيل متاحة. اختر مكتب الشركة.";
            }
            else if (!cpId.HasValue || cpId.Value == 0)
            {
                fieldErrors[nameof(SmartPayCheckoutViewModel.TargetCollectionPointAccountId)] =
                    "يرجى اختيار نقطة التحصيل.";
            }
            else
            {
                bool cpOk = await ClientPortalCollectionPointSelector.IsEligibleAccountAsync(
                    Db, cpId.Value, command.NetworkId);
                if (!cpOk)
                {
                    fieldErrors[nameof(SmartPayCheckoutViewModel.TargetCollectionPointAccountId)] =
                        "نقطة التحصيل المختارة غير متاحة لشبكتك.";
                }
            }
        }

        if (fieldErrors.Count > 0)
        {
            SmartPayCheckoutViewModel redisplay =
                await BuildCheckoutFormAsync(command.Client, command.NetworkId, ct);
            redisplay.Flow = flow;
            redisplay.Amount = flow == SmartPayFlow.Subscription ? expectedAmount : redisplay.Amount;
            redisplay.WalletTopUpAmount = flow == SmartPayFlow.WalletTopUp
                ? command.Amount
                : redisplay.WalletTopUpAmount;
            redisplay.RecipientTarget = recipient;
            redisplay.TargetCollectionPointAccountId = cpId;
            return SmartPayServiceResult.Fail(fieldErrors: fieldErrors, redisplay: redisplay);
        }

        int companyNetworkId = options.CompanyNetworkId > 0
            ? options.CompanyNetworkId
            : (await smartPaySettings.ResolveCompanyNetworkIdAsync(command.NetworkId, ct) ?? command.NetworkId);
        string publicCode = SmartPaySubscriberCode.Build(
            companyNetworkId,
            priced.PhoneNumber,
            priced.Id);

        ClientPaymentIntentPurpose purpose = flow == SmartPayFlow.WalletTopUp
            ? ClientPaymentIntentPurpose.WalletTopUp
            : (options.AllocationPolicy == SmartPayAllocationPolicy.WalletOnly
                ? ClientPaymentIntentPurpose.WalletOnly
                : ClientPaymentIntentPurpose.AutoAllocate);

        DateTime now = DateTime.Now;
        ClientPaymentIntent? open = await Db.ClientPaymentIntents
            .Where(i =>
                i.ClientId == command.Client.Id &&
                i.ExpiresAt > now &&
                (i.Status == ClientPaymentIntentStatus.PendingCheckout ||
                 i.Status == ClientPaymentIntentStatus.AwaitingReview) &&
                ((flow == SmartPayFlow.WalletTopUp &&
                  i.Purpose == ClientPaymentIntentPurpose.WalletTopUp) ||
                 (flow == SmartPayFlow.Subscription &&
                  i.Purpose != ClientPaymentIntentPurpose.WalletTopUp)))
            .OrderByDescending(i => i.Id)
            .FirstOrDefaultAsync(ct);
        if (open != null)
        {
            open.PublicCode = publicCode;
            open.ExpectedAmount = expectedAmount;
            open.Purpose = purpose;
            if (open.Status == ClientPaymentIntentStatus.PendingCheckout)
            {
                open.RecipientTarget = recipient;
                open.TargetCollectionPointAccountId =
                    recipient == ClientWalletTopUpRecipientTarget.CollectionPoint ? cpId : null;
            }

            open.ExpiresAt = now.AddMinutes(options.IntentTtlMinutes);
            await Db.SaveChangesAsync(ct);
            return SmartPayServiceResult.Ok(open.Id);
        }

        ClientPaymentIntent intent = new()
        {
            PublicCode = publicCode,
            ClientId = command.Client.Id,
            NetworkId = command.NetworkId,
            RecipientTarget = recipient,
            TargetCollectionPointAccountId =
                recipient == ClientWalletTopUpRecipientTarget.CollectionPoint ? cpId : null,
            ExpectedAmount = expectedAmount,
            Currency = priced.AccountCurrency,
            Purpose = purpose,
            Status = ClientPaymentIntentStatus.PendingCheckout,
            Provider = ClientPaymentProvider.ShamCash,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(options.IntentTtlMinutes),
            CreatedByUserId = command.CreatedByUserId
        };

        Db.ClientPaymentIntents.Add(intent);
        await Db.SaveChangesAsync(ct);
        return SmartPayServiceResult.Ok(intent.Id);
    }

    public async Task<SmartPayIntentDetailsViewModel?> GetDetailsForClientAsync(
        int intentId,
        int clientId,
        CancellationToken ct = default)
    {
        ClientPaymentIntent? intent = await Db.ClientPaymentIntents
            .AsNoTracking()
            .Include(i => i.TargetCollectionPointAccount)
            .ThenInclude(a => a!.User)
            .FirstOrDefaultAsync(i => i.Id == intentId && i.ClientId == clientId, ct);
        if (intent == null)
        {
            return null;
        }

        await TryMarkExpiredAsync(intent.Id, ct);
        intent = await Db.ClientPaymentIntents.AsNoTracking()
            .Include(i => i.TargetCollectionPointAccount)
            .ThenInclude(a => a!.User)
            .FirstAsync(i => i.Id == intentId, ct);

        string? qr = intent.RecipientTarget == ClientWalletTopUpRecipientTarget.CollectionPoint
            ? intent.TargetCollectionPointAccount?.User?.ShamCashQrCodePath
            : await ResolveCompanyManagerQrAsync(intent.NetworkId, ct);

        string? recipientName = intent.RecipientTarget == ClientWalletTopUpRecipientTarget.CompanyManager
            ? "مكتب الشركة"
            : intent.TargetCollectionPointAccount?.User?.FullName
              ?? intent.TargetCollectionPointAccount?.User?.UserName
              ?? "نقطة تحصيل";

        SmartPayCompanyOptions options =
            await smartPaySettings.GetOptionsForNetworkAsync(intent.NetworkId, ct);

        bool isApiChannel = string.Equals(
            intent.ChannelKey,
            Channels.ShamCashApiPaymentChannel.ChannelKey,
            StringComparison.OrdinalIgnoreCase);

        return new SmartPayIntentDetailsViewModel
        {
            IntentId = intent.Id,
            PublicCode = intent.PublicCode,
            ExpectedAmount = intent.ExpectedAmount,
            Status = intent.Status,
            Purpose = intent.Purpose,
            Flow = SmartPayFlowHelper.FromPurpose(intent.Purpose),
            ExpiresAt = intent.ExpiresAt,
            ShamCashQrCodePath = isApiChannel ? null : qr,
            RecipientTarget = intent.RecipientTarget,
            RecipientDisplayName = recipientName,
            ProviderTxnId = intent.ProviderTxnId,
            ReceiptImagePath = intent.ReceiptImagePath,
            PayerNote = intent.PayerNote,
            AllocatedToSubscription = intent.AllocatedToSubscription,
            AllocatedToWallet = intent.AllocatedToWallet,
            CyclesApplied = intent.CyclesApplied,
            NewExpirationDate = intent.NewExpirationDate,
            ConfirmedAmount = intent.ConfirmedAmount,
            AdminNotes = intent.AdminNotes,
            CanSubmitProof = !isApiChannel &&
                intent.Status is ClientPaymentIntentStatus.PendingCheckout
                    or ClientPaymentIntentStatus.AwaitingReview
                && intent.ExpiresAt > DateTime.Now,
            AllocationPolicy = options.AllocationPolicy,
            ChannelKey = intent.ChannelKey,
            RenewalNet = intent.RenewalNet,
            PlatformFee = intent.PlatformFee,
            PaymentUrl = intent.PaymentUrl,
            ProviderBillNo = intent.ProviderBillNo,
            InvoiceDisclosureArabic = isApiChannel
                ? ShamCash.ShamCashMerchantModel.SubscriberDisclosureArabic
                : null
        };
    }

    public async Task<SmartPayServiceResult> SubmitProofAsync(
        SubmitSmartPayProofCommand command,
        CancellationToken ct = default)
    {
        ClientPaymentIntent? intent = await Db.ClientPaymentIntents
            .FirstOrDefaultAsync(i => i.Id == command.IntentId && i.ClientId == command.ClientId, ct);
        if (intent == null)
        {
            return SmartPayServiceResult.Fail("طلب الدفع غير موجود.");
        }

        if (intent.ExpiresAt <= DateTime.Now &&
            intent.Status is ClientPaymentIntentStatus.PendingCheckout or ClientPaymentIntentStatus.AwaitingReview)
        {
            intent.Status = ClientPaymentIntentStatus.Expired;
            await Db.SaveChangesAsync(ct);
            return SmartPayServiceResult.Fail("انتهت صلاحية طلب الدفع. أنشئ طلباً جديداً.");
        }

        if (intent.Status is not (ClientPaymentIntentStatus.PendingCheckout or ClientPaymentIntentStatus.AwaitingReview))
        {
            return SmartPayServiceResult.Fail("لا يمكن تعديل إثبات هذا الطلب في حالته الحالية.");
        }

        PaymentChannelProofValidation proof = paymentChannels
            .Resolve(ClientPaymentProvider.ShamCash)
            .ValidateProof(new PaymentChannelProofRequest { ProviderTxnId = command.ProviderTxnId });
        bool proofOk = proof.Ok;
        string? proofErr = proof.Error;
        Dictionary<string, string> fieldErrors = new();
        if (!proofOk)
        {
            fieldErrors[nameof(SmartPayIntentDetailsViewModel.ProviderTxnId)] =
                proofErr ?? "رقم العملية غير صالح.";
        }

        if (command.ReceiptImage == null || command.ReceiptImage.Length == 0)
        {
            if (string.IsNullOrWhiteSpace(intent.ReceiptImagePath))
            {
                fieldErrors[nameof(SmartPayIntentDetailsViewModel.ReceiptImagePath)] =
                    "يرجى رفع صورة الإيصال.";
            }
        }
        else if (ImageUploadRules.IsTooLarge(command.ReceiptImage))
        {
            fieldErrors[nameof(SmartPayIntentDetailsViewModel.ReceiptImagePath)] =
                ImageUploadRules.MaxReceiptImageSizeMessage;
        }

        string normalizedTxn = command.ProviderTxnId.Trim();
        bool txnUsed = await Db.ClientPaymentIntents.AnyAsync(
            i => i.ProviderTxnId == normalizedTxn && i.Id != intent.Id, ct);
        if (txnUsed)
        {
            fieldErrors[nameof(SmartPayIntentDetailsViewModel.ProviderTxnId)] =
                "رقم العملية مستخدم مسبقاً على طلب آخر.";
        }

        if (fieldErrors.Count > 0)
        {
            return SmartPayServiceResult.Fail(fieldErrors: fieldErrors);
        }

        string? receiptPath = intent.ReceiptImagePath;
        if (command.ReceiptImage != null && command.ReceiptImage.Length > 0)
        {
            string[] allowed = [".jpg", ".jpeg", ".png", ".gif", ".webp"];
            string? ext = Path.GetExtension(command.ReceiptImage.FileName)?.ToLowerInvariant();
            if (string.IsNullOrEmpty(ext) || !allowed.Contains(ext))
            {
                fieldErrors[nameof(SmartPayIntentDetailsViewModel.ReceiptImagePath)] =
                    "يرجى رفع صورة بصيغة مقبولة (JPG, PNG, GIF, WebP).";
                return SmartPayServiceResult.Fail(fieldErrors: fieldErrors);
            }

            byte[] receiptBytes;
            try
            {
                await using Stream input = command.ReceiptImage.OpenReadStream();
                receiptBytes = await SafeRasterImage.ReadAndValidateAsync(input, ct);
            }
            catch (UnsupportedRasterImageException)
            {
                fieldErrors[nameof(SmartPayIntentDetailsViewModel.ReceiptImagePath)] =
                    "يرجى رفع صورة بصيغة مقبولة (JPG, PNG, GIF, WebP).";
                return SmartPayServiceResult.Fail(fieldErrors: fieldErrors);
            }

            string uploadsFolder = Path.Combine(command.WebRootPath, "uploads", "receipts");
            Directory.CreateDirectory(uploadsFolder);
            string uniqueFileName = $"{Guid.NewGuid():N}{ext}";
            string filePath = Path.Combine(uploadsFolder, uniqueFileName);
            await File.WriteAllBytesAsync(filePath, receiptBytes, ct);

            receiptPath = $"/uploads/receipts/{uniqueFileName}";
        }

        intent.ProviderTxnId = normalizedTxn;
        intent.ReceiptImagePath = receiptPath;
        intent.PayerNote = string.IsNullOrWhiteSpace(command.PayerNote)
            ? null
            : command.PayerNote.Trim();
        intent.ProofSubmittedAt = DateTime.Now;
        intent.Status = ClientPaymentIntentStatus.AwaitingReview;
        await Db.SaveChangesAsync(ct);

        Client? client = await Db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == intent.ClientId, ct);
        await requestNotifications.NotifySmartPayProofSubmittedAsync(
            intent,
            client?.Name ?? client?.UserName);

        return SmartPayServiceResult.Ok(intent.Id);
    }

    public async Task ExpireOverdueAsync(CancellationToken ct = default)
    {
        DateTime now = DateTime.Now;
        List<ClientPaymentIntent> overdue = await Db.ClientPaymentIntents
            .Where(i =>
                i.ExpiresAt <= now &&
                (i.Status == ClientPaymentIntentStatus.PendingCheckout ||
                 i.Status == ClientPaymentIntentStatus.AwaitingReview))
            .Take(200)
            .ToListAsync(ct);
        if (overdue.Count == 0)
        {
            return;
        }

        foreach (ClientPaymentIntent intent in overdue)
        {
            intent.Status = ClientPaymentIntentStatus.Expired;
        }

        await Db.SaveChangesAsync(ct);
    }

    private async Task TryMarkExpiredAsync(int intentId, CancellationToken ct)
    {
        ClientPaymentIntent? intent = await Db.ClientPaymentIntents
            .FirstOrDefaultAsync(i => i.Id == intentId, ct);
        if (intent == null)
        {
            return;
        }

        if (intent.ExpiresAt <= DateTime.Now &&
            intent.Status is ClientPaymentIntentStatus.PendingCheckout or ClientPaymentIntentStatus.AwaitingReview)
        {
            intent.Status = ClientPaymentIntentStatus.Expired;
            await Db.SaveChangesAsync(ct);
        }
    }

    private async Task<List<ClientPortalCollectionPointOption>> BuildCollectionPointOptionsAsync(
        int networkId,
        double? clientLatitude,
        double? clientLongitude,
        CancellationToken ct)
    {
        List<int> scope = await ClientPortalCollectionPointSelector.GetEligibleNetworkScopeIdsAsync(Db, networkId);
        List<CollectionPointAccount> accounts = await ClientPortalCollectionPointSelector
            .QueryEligibleAccounts(Db, scope)
            .ToListAsync(ct);

        List<ClientPortalCollectionPointOption> options = accounts.Select(a =>
        {
            string displayName = a.User != null
                ? (!string.IsNullOrWhiteSpace(a.User.FullName) ? a.User.FullName! : a.User.UserName ?? $"#{a.Id}")
                : $"نقطة تحصيل #{a.Id}";
            double? lat = a.User?.AddressLatitude;
            double? lng = a.User?.AddressLongitude;

            return new ClientPortalCollectionPointOption
            {
                CollectionPointAccountId = a.Id,
                DisplayName = displayName,
                ShamCashQrCodePath = a.User?.ShamCashQrCodePath,
                Latitude = lat,
                Longitude = lng,
                DistanceMeters = CollectionPointProximity.DistanceMeters(
                    clientLatitude, clientLongitude, lat, lng)
            };
        }).ToList();

        return CollectionPointProximity.OrderNearestFirst(
            options,
            o => o.DistanceMeters,
            o => o.DisplayName).ToList();
    }

    private async Task<string?> ResolveCompanyManagerQrAsync(int networkId, CancellationToken ct) =>
        await Db.Networks
            .AsNoTracking()
            .Where(n => n.Id == networkId)
            .Select(n => n.ManagerUser != null ? n.ManagerUser.ShamCashQrCodePath : null)
            .FirstOrDefaultAsync(ct);
}
