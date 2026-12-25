using RadaTik.Models;

namespace RadaTik.Domain.Erp;

/// <summary>يفصل مبالغ الليرة عن الدولار حتى لا تُجمع عملتان في رقم واحد.</summary>
public static class ErpAmountSplit
{
    public readonly record struct Totals(decimal Syp, decimal Usd)
    {
        public bool HasSyp => Syp != 0m;
        public bool HasUsd => Usd != 0m;
    }

    public static Totals Of(IEnumerable<(decimal Amount, PricingCurrency Currency)> amounts)
    {
        decimal syp = 0m;
        decimal usd = 0m;
        foreach ((decimal amount, PricingCurrency currency) in amounts)
        {
            if (currency == PricingCurrency.USD)
            {
                usd += amount;
            }
            else
            {
                syp += amount;
            }
        }

        return new Totals(syp, usd);
    }
}
