using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Domain.ValueObjects;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Services.Clients;

public sealed class ClientPortalTopUpRequestService(
    ApplicationDbContext context,
    IRequestNotificationService requestNotificationService)
    : ApplicationServiceBase(context), IClientPortalTopUpRequestService
{
    public async Task<int?> ResolveNetworkIdAsync(int clientId, CancellationToken ct = default)
    {
        Client? entity = await Db.Clients
            .AsNoTracking()
            .Include(c => c.MikroTikServer)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (entity == null)
        {
            return null;
        }

        return entity.NetworkId ?? entity.MikroTikServer?.NetworkId;
    }

    public async Task<ClientPortalTopUpRequestViewModel> BuildFormAsync(
        Client client,
        int networkId,
        CancellationToken ct = default)
    {
        List<ClientPortalPaymentMethodOption> paymentOptions = await LoadPaymentOptionsAsync(ct);
        return new ClientPortalTopUpRequestViewModel
        {
            ClientId = client.Id,
            WalletBalance = client.Balance,
            PaymentMethodOptions = paymentOptions,
            CollectionPointOptions = await BuildCollectionPointOptionsAsync(
                networkId, client.Latitude, client.Longitude, ct),
            ShamCashPaymentMethodId = ResolveShamCashPaymentMethodId(paymentOptions),
            CompanyManagerShamCashQrCodePath = await ResolveCompanyManagerShamCashQrCodePathAsync(networkId, ct)
        };
    }

    public async Task<ClientPortalTopUpSubmitOutcome> SubmitAsync(
        ClientPortalTopUpSubmitCommand command,
        CancellationToken ct = default)
    {
        List<ClientPortalPaymentMethodOption> paymentOptions = await LoadPaymentOptionsAsync(ct);
        HashSet<int> allowedIds = paymentOptions.Select(p => p.Id).ToHashSet();
        Dictionary<string, string> fieldErrors = new();

        ServiceResult<MoneyAmount> money = MoneyAmount.TryCreate(command.Amount, command.Client.AccountCurrency);
        if (!money.IsSuccess)
        {
            fieldErrors[nameof(ClientPortalTopUpRequestViewModel.Amount)] =
                money.ErrorMessage ?? "المبلغ يجب أن يكون أكبر من صفر.";
        }

        if (!allowedIds.Contains(command.PaymentMethodId))
        {
            fieldErrors[nameof(ClientPortalTopUpRequestViewModel.PaymentMethodId)] = "طريقة الدفع غير صالحة.";
        }

        if (command.RecipientTarget == ClientWalletTopUpRecipientTarget.CollectionPoint)
        {
            bool hasCp = await ClientPortalCollectionPointSelector.HasAnyEligibleAsync(Db, command.NetworkId);
            if (!hasCp)
            {
                fieldErrors[nameof(ClientPortalTopUpRequestViewModel.RecipientTarget)] =
                    "لا توجد نقطة تحصيل متاحة لشبكتك حالياً.";
            }
            else if (!command.TargetCollectionPointAccountId.HasValue || command.TargetCollectionPointAccountId == 0)
            {
                fieldErrors[nameof(ClientPortalTopUpRequestViewModel.TargetCollectionPointAccountId)] =
                    "يرجى اختيار نقطة التحصيل.";
            }
            else
            {
                bool cpOk = await ClientPortalCollectionPointSelector.IsEligibleAccountAsync(
                    Db, command.TargetCollectionPointAccountId.Value, command.NetworkId);
                if (!cpOk)
                {
                    fieldErrors[nameof(ClientPortalTopUpRequestViewModel.TargetCollectionPointAccountId)] =
                        "نقطة التحصيل المختارة غير متاحة لشبكتك.";
                }
            }
        }

        PaymentMethod? pm = null;
        if (allowedIds.Contains(command.PaymentMethodId))
        {
            pm = await Db.PaymentMethods.AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == command.PaymentMethodId && m.IsActive, ct);
        }

        bool isCash = pm?.IsCash == true;
        if (!isCash)
        {
            if (string.IsNullOrWhiteSpace(command.ReferenceNumber))
            {
                fieldErrors[nameof(ClientPortalTopUpRequestViewModel.ReferenceNumber)] =
                    "يرجى إدخال رقم الإشعار أو المرجع.";
            }

            if (command.ReceiptImage == null || command.ReceiptImage.Length == 0)
            {
                fieldErrors[nameof(ClientPortalTopUpRequestViewModel.ReceiptImage)] =
                    "يرجى رفع صورة الإيصال.";
            }
            else if (ImageUploadRules.IsTooLarge(command.ReceiptImage))
            {
                fieldErrors[nameof(ClientPortalTopUpRequestViewModel.ReceiptImage)] =
                    ImageUploadRules.MaxReceiptImageSizeMessage;
            }
        }

        if (fieldErrors.Count > 0)
        {
            return ClientPortalTopUpSubmitOutcome.Fail(
                fieldErrors: fieldErrors,
                redisplay: await BuildRedisplayAsync(command, paymentOptions, ct));
        }

        string? receiptPath = null;
        if (!isCash && command.ReceiptImage != null && command.ReceiptImage.Length > 0)
        {
            string[] allowedExtensions = [".jpg", ".jpeg", ".png", ".gif", ".webp"];
            string? ext = Path.GetExtension(command.ReceiptImage.FileName)?.ToLowerInvariant();
            if (string.IsNullOrEmpty(ext) || !allowedExtensions.Contains(ext))
            {
                fieldErrors[nameof(ClientPortalTopUpRequestViewModel.ReceiptImage)] =
                    "يرجى رفع صورة بصيغة مقبولة (JPG, PNG, GIF, WebP).";
                return ClientPortalTopUpSubmitOutcome.Fail(
                    fieldErrors: fieldErrors,
                    redisplay: await BuildRedisplayAsync(command, paymentOptions, ct));
            }

            string uploadsFolder = Path.Combine(command.WebRootPath, "uploads", "receipts");
            Directory.CreateDirectory(uploadsFolder);
            string uniqueFileName = $"{Guid.NewGuid():N}{ext}";
            string filePath = Path.Combine(uploadsFolder, uniqueFileName);
            await using (FileStream stream = new(filePath, FileMode.Create))
            {
                await command.ReceiptImage.CopyToAsync(stream, ct);
            }

            receiptPath = $"/uploads/receipts/{uniqueFileName}";
        }

        ClientWalletTopUpRequest entity = new()
        {
            ClientId = command.Client.Id,
            NetworkId = command.NetworkId,
            RecipientTarget = command.RecipientTarget,
            TargetCollectionPointAccountId = command.RecipientTarget == ClientWalletTopUpRecipientTarget.CollectionPoint
                ? command.TargetCollectionPointAccountId
                : null,
            Amount = command.Amount,
            PaymentMethodId = command.PaymentMethodId,
            ReferenceNumber = string.IsNullOrWhiteSpace(command.ReferenceNumber)
                ? null
                : command.ReferenceNumber.Trim(),
            ReceiptImagePath = receiptPath,
            Notes = string.IsNullOrWhiteSpace(command.Notes) ? null : command.Notes.Trim(),
            Status = ClientWalletTopUpRequestStatus.Pending,
            RequestedByUserId = command.RequestedByUserId,
            RequestedAt = DateTime.Now
        };

        Db.ClientWalletTopUpRequests.Add(entity);
        await Db.SaveChangesAsync(ct);

        await requestNotificationService.NotifyClientWalletTopUpRequestSubmittedAsync(
            entity,
            command.Client.Name ?? command.Client.UserName);

        return ClientPortalTopUpSubmitOutcome.Ok();
    }

    private async Task<ClientPortalTopUpRequestViewModel> BuildRedisplayAsync(
        ClientPortalTopUpSubmitCommand command,
        List<ClientPortalPaymentMethodOption> paymentOptions,
        CancellationToken ct)
    {
        return new ClientPortalTopUpRequestViewModel
        {
            ClientId = command.Client.Id,
            WalletBalance = command.Client.Balance,
            RecipientTarget = command.RecipientTarget,
            TargetCollectionPointAccountId = command.TargetCollectionPointAccountId,
            Amount = command.Amount,
            PaymentMethodId = command.PaymentMethodId,
            ReferenceNumber = command.ReferenceNumber,
            Notes = command.Notes,
            PaymentMethodOptions = paymentOptions,
            CollectionPointOptions = await BuildCollectionPointOptionsAsync(
                command.NetworkId, command.Client.Latitude, command.Client.Longitude, ct),
            ShamCashPaymentMethodId = ResolveShamCashPaymentMethodId(paymentOptions),
            CompanyManagerShamCashQrCodePath =
                await ResolveCompanyManagerShamCashQrCodePathAsync(command.NetworkId, ct)
        };
    }

    private async Task<List<ClientPortalPaymentMethodOption>> LoadPaymentOptionsAsync(CancellationToken ct)
    {
        List<PaymentMethod> activeMethods = await Db.PaymentMethods
            .AsNoTracking()
            .Where(m => m.IsActive)
            .OrderBy(m => m.DisplayOrder)
            .ThenBy(m => m.Name)
            .ToListAsync(ct);
        return BuildClientPortalPaymentMethodOptions(activeMethods);
    }

    private static List<ClientPortalPaymentMethodOption> BuildClientPortalPaymentMethodOptions(
        IReadOnlyList<PaymentMethod> active)
    {
        List<PaymentMethod> list = active.ToList();
        PaymentMethod? cash = list.FirstOrDefault(m => string.Equals(m.Name, "نقدي", StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(m => m.IsCash)
            ?? list.FirstOrDefault(m => string.Equals(m.Name, "كاش", StringComparison.OrdinalIgnoreCase));
        PaymentMethod? sham = list.FirstOrDefault(m => string.Equals(m.Name, "شام كاش", StringComparison.OrdinalIgnoreCase));
        PaymentMethod? bank = list.FirstOrDefault(m => string.Equals(m.Name, "بنك", StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(m => m.Name.StartsWith("بنك", StringComparison.OrdinalIgnoreCase));

        List<ClientPortalPaymentMethodOption> result = [];
        if (cash != null)
        {
            result.Add(new ClientPortalPaymentMethodOption { Id = cash.Id, Label = "نقدي", IsCash = cash.IsCash });
        }

        if (sham != null)
        {
            result.Add(new ClientPortalPaymentMethodOption { Id = sham.Id, Label = "شام كاش", IsCash = sham.IsCash });
        }

        if (bank != null)
        {
            result.Add(new ClientPortalPaymentMethodOption { Id = bank.Id, Label = "بنك", IsCash = bank.IsCash });
        }

        return result;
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

    private static int? ResolveShamCashPaymentMethodId(IReadOnlyCollection<ClientPortalPaymentMethodOption> options) =>
        options.FirstOrDefault(p => string.Equals(p.Label, "شام كاش", StringComparison.OrdinalIgnoreCase))?.Id;

    private async Task<string?> ResolveCompanyManagerShamCashQrCodePathAsync(int networkId, CancellationToken ct) =>
        await Db.Networks
            .AsNoTracking()
            .Where(n => n.Id == networkId)
            .Select(n => n.ManagerUser != null ? n.ManagerUser.ShamCashQrCodePath : null)
            .FirstOrDefaultAsync(ct);
}
