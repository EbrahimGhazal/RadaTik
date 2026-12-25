using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;

namespace RadaTik.Services.Payments.Settlement;

/// <summary>بعد الإيداع: أقصى دورات تجديد ممكنة عبر SelfRenewOrchestrator.</summary>
public sealed class AutoAllocateSettlementHandler(
    ApplicationDbContext db,
    IClientPortalSelfRenewOrchestrator selfRenew) : IPaymentSettlementOutcomeHandler
{
    private const int MaxRenewCyclesPerSettle = 24;

    public bool CanHandle(ClientPaymentIntentPurpose purpose) =>
        purpose is not (ClientPaymentIntentPurpose.WalletOnly or ClientPaymentIntentPurpose.WalletTopUp);

    public async Task<PaymentSettlementAllocation> AllocateAsync(
        ClientPaymentIntent intent,
        string processorUserId,
        CancellationToken ct = default)
    {
        Client? client = await db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == intent.ClientId, ct);
        if (client == null)
        {
            return new PaymentSettlementAllocation
            {
                AllocatedToWallet = intent.ConfirmedAmount ?? intent.ExpectedAmount
            };
        }

        decimal allocatedToSub = 0m;
        int cycles = 0;

        bool apiGrossUp = string.Equals(
            intent.ChannelKey,
            Channels.ShamCashApiPaymentChannel.ChannelKey,
            StringComparison.OrdinalIgnoreCase);

        int maxCycles = apiGrossUp
            ? Math.Clamp(intent.BillableMonths ?? 1, 1, MaxRenewCyclesPerSettle)
            : MaxRenewCyclesPerSettle;

        // لكل دورة: سعر الشهر المخزّن (لا إجمالي الأشهر دفعة واحدة)
        decimal? fixedPerCycle = null;
        if (apiGrossUp)
        {
            if (intent.CyclePrice is > 0m)
            {
                fixedPerCycle = intent.CyclePrice;
            }
            else if (intent.RenewalNet is > 0m && maxCycles > 0)
            {
                fixedPerCycle = Math.Round(
                    intent.RenewalNet.Value / maxCycles,
                    2,
                    MidpointRounding.AwayFromZero);
            }
        }

        for (int i = 0; i < maxCycles; i++)
        {
            string cycleRef = BuildCycleReference(intent.PublicCode, i + 1);
            ClientPortalSelfRenewOutcome renew = await selfRenew.ExecuteAsync(
                new ClientPortalSelfRenewCommand
                {
                    ClientId = intent.ClientId,
                    ActorUserId = processorUserId,
                    ExactReferenceNumber = cycleRef,
                    Notes = $"توزيع تلقائي من شام كاش الذكي {intent.PublicCode}",
                    ReferencePrefix = "SMARTPAY",
                    OperationType = ClientRenewalMarkers.SmartPayRenewalOperationType,
                    FixedAmountDue = fixedPerCycle,
                    SkipCollectionCommissionCharge = intent.SkipCollectionCommission
                        || (intent.PlatformFee ?? 0m) > 0m
                        || apiGrossUp
                },
                ct);

            if (renew.Status != ClientPortalSelfRenewStatus.Success)
            {
                break;
            }

            cycles++;
            allocatedToSub += renew.AmountDebited ?? 0m;
            if (renew.AmountDebited is null or <= 0)
            {
                break;
            }
        }

        client = await db.Clients.AsNoTracking()
            .FirstAsync(c => c.Id == intent.ClientId, ct);
        return new PaymentSettlementAllocation
        {
            CyclesApplied = cycles,
            AllocatedToSubscription = allocatedToSub,
            AllocatedToWallet = client.Balance,
            NewExpirationDate = client.AccountExpirationDate
        };
    }

    private static string BuildCycleReference(string publicCode, int cycle)
    {
        string raw = $"{publicCode}-C{cycle}";
        return raw.Length <= 40 ? raw : raw[..40];
    }
}
