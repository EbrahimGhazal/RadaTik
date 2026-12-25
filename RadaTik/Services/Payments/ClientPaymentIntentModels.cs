using Microsoft.AspNetCore.Http;
using RadaTik.Models;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Services.Payments;

/// <summary>مسار شام كاش في بوابة المشترك.</summary>
public enum SmartPayFlow
{
    /// <summary>تجديد اشتراك (مبلغ دورة ثابت).</summary>
    Subscription = 1,

    /// <summary>شحن محفظة (مبلغ حر، يبقى في المحفظة).</summary>
    WalletTopUp = 2
}

public sealed class SmartPayCheckoutViewModel
{
    public int ClientId { get; set; }
    public decimal WalletBalance { get; set; }

    /// <summary>مبلغ مسار الاشتراك (دورة واحدة).</summary>
    public decimal Amount { get; set; }

    /// <summary>مبلغ مسار شحن المحفظة (حر).</summary>
    public decimal WalletTopUpAmount { get; set; }

    public SmartPayFlow Flow { get; set; } = SmartPayFlow.Subscription;

    public ClientWalletTopUpRecipientTarget RecipientTarget { get; set; } =
        ClientWalletTopUpRecipientTarget.CompanyManager;
    public int? TargetCollectionPointAccountId { get; set; }
    public List<ClientPortalCollectionPointOption> CollectionPointOptions { get; set; } = [];
    public string? CompanyManagerShamCashQrCodePath { get; set; }
    public bool FeatureEnabled { get; set; }
    public SmartPayAllocationPolicy AllocationPolicy { get; set; } =
        SmartPayAllocationPolicy.AutoAllocate;
    public int IntentTtlMinutes { get; set; } = 60;

    /// <summary>سعر دورة تجديد واحدة (بعد VIP + ضريبة).</summary>
    public decimal SuggestedCycleAmount { get; set; }

    public decimal SuggestedBasePrice { get; set; }
    public decimal SuggestedVatAmount { get; set; }
    public bool HasValidSuggestedPrice { get; set; }
    public string? SuggestedPriceNote { get; set; }

    /// <summary>كود ثابت: دليل الشركة + الجوال (أرقام فقط).</summary>
    public string FixedPayCode { get; set; } = string.Empty;

    public int? OpenSubscriptionIntentId { get; set; }
    public int? OpenWalletTopUpIntentId { get; set; }

    /// <summary>للتوافق مع الشاشات القديمة.</summary>
    public int? OpenIntentId => OpenSubscriptionIntentId ?? OpenWalletTopUpIntentId;
}

public sealed class SmartPayIntentDetailsViewModel
{
    public int IntentId { get; set; }
    public string PublicCode { get; set; } = string.Empty;
    public decimal ExpectedAmount { get; set; }
    public ClientPaymentIntentStatus Status { get; set; }
    public ClientPaymentIntentPurpose Purpose { get; set; }
    public SmartPayFlow Flow { get; set; }
    public DateTime ExpiresAt { get; set; }
    public string? ShamCashQrCodePath { get; set; }
    public ClientWalletTopUpRecipientTarget RecipientTarget { get; set; }
    public string? RecipientDisplayName { get; set; }
    public string? ProviderTxnId { get; set; }
    public string? ReceiptImagePath { get; set; }
    public string? PayerNote { get; set; }
    public decimal AllocatedToSubscription { get; set; }
    public decimal AllocatedToWallet { get; set; }
    public int CyclesApplied { get; set; }
    public DateTime? NewExpirationDate { get; set; }
    public decimal? ConfirmedAmount { get; set; }
    public string? AdminNotes { get; set; }
    public bool CanSubmitProof { get; set; }
    public SmartPayAllocationPolicy AllocationPolicy { get; set; }

    public string ChannelKey { get; set; } = "ShamCash";
    public decimal? RenewalNet { get; set; }
    public decimal? PlatformFee { get; set; }
    public string? PaymentUrl { get; set; }
    public string? ProviderBillNo { get; set; }
    public string? InvoiceDisclosureArabic { get; set; }

    public string FlowLabel => Flow == SmartPayFlow.WalletTopUp ? "شحن محفظة" : "تجديد اشتراك";
}

public sealed class CreateSmartPayIntentCommand
{
    public required Client Client { get; init; }
    public required int NetworkId { get; init; }
    public required string CreatedByUserId { get; init; }
    public required decimal Amount { get; init; }
    public required ClientWalletTopUpRecipientTarget RecipientTarget { get; init; }
    public int? TargetCollectionPointAccountId { get; init; }
    public SmartPayFlow Flow { get; init; } = SmartPayFlow.Subscription;
}

public static class SmartPayFlowHelper
{
    public static SmartPayFlow FromPurpose(ClientPaymentIntentPurpose purpose) =>
        purpose == ClientPaymentIntentPurpose.WalletTopUp
            ? SmartPayFlow.WalletTopUp
            : SmartPayFlow.Subscription;

    public static bool MatchesFlow(ClientPaymentIntentPurpose purpose, SmartPayFlow flow) =>
        flow == SmartPayFlow.WalletTopUp
            ? purpose == ClientPaymentIntentPurpose.WalletTopUp
            : purpose != ClientPaymentIntentPurpose.WalletTopUp;

    public static string PurposeBadge(ClientPaymentIntentPurpose purpose) =>
        purpose == ClientPaymentIntentPurpose.WalletTopUp
            ? "شحن محفظة"
            : purpose == ClientPaymentIntentPurpose.WalletOnly
                ? "محفظة فقط"
                : "تجديد اشتراك";
}


public sealed class SubmitSmartPayProofCommand
{
    public required int IntentId { get; init; }
    public required int ClientId { get; init; }
    public required string ProviderTxnId { get; init; }
    public IFormFile? ReceiptImage { get; init; }
    public string? PayerNote { get; init; }
    public required string WebRootPath { get; init; }
}

public sealed class SmartPayServiceResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public Dictionary<string, string> FieldErrors { get; init; } = new();
    public int? IntentId { get; init; }
    public SmartPayCheckoutViewModel? Redisplay { get; init; }
    public SmartPayIntentDetailsViewModel? Details { get; init; }

    public static SmartPayServiceResult Ok(int intentId) =>
        new() { Success = true, IntentId = intentId };

    public static SmartPayServiceResult Fail(
        string? error = null,
        Dictionary<string, string>? fieldErrors = null,
        SmartPayCheckoutViewModel? redisplay = null) =>
        new()
        {
            Success = false,
            ErrorMessage = error,
            FieldErrors = fieldErrors ?? new(),
            Redisplay = redisplay
        };
}

public sealed class SmartPaySettlementResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public int CyclesApplied { get; init; }
    public decimal AllocatedToSubscription { get; init; }
    public decimal AllocatedToWallet { get; init; }
    public DateTime? NewExpirationDate { get; init; }

    public static SmartPaySettlementResult Ok(
        int cycles,
        decimal toSub,
        decimal toWallet,
        DateTime? newExp) =>
        new()
        {
            Success = true,
            CyclesApplied = cycles,
            AllocatedToSubscription = toSub,
            AllocatedToWallet = toWallet,
            NewExpirationDate = newExp
        };

    public static SmartPaySettlementResult Fail(string message) =>
        new() { Success = false, ErrorMessage = message };
}

public sealed class ShamCashCheckoutInfo
{
    public string InstructionsHtml { get; init; } = string.Empty;
    public string? QrCodePath { get; init; }
}
