using RadaTik.Models;

namespace RadaTik.Areas.CompanyAdmin.ViewModels;

public sealed class MaterialInvoiceBoardRow
{
    public int Id { get; init; }
    public DateTime Date { get; init; }
    public string Party { get; init; } = "—";
    public decimal Total { get; init; }
    public PricingCurrency Currency { get; init; }
    public bool IsPaid { get; init; }
    public bool IsCancelled { get; init; }
}

public sealed class MaterialInvoiceBoardModel
{
    public string PartyLabel { get; init; } = "الطرف";
    public string EmptyText { get; init; } = "لا توجد فواتير.";
    public IReadOnlyList<MaterialInvoiceBoardRow> Rows { get; init; } = [];
}

public sealed class MaterialInvoiceLedgerNoteModel
{
    public bool IsSales { get; init; }
    public bool IsPaid { get; init; }
    public bool IsCancelled { get; init; }
    public bool ViaWallet { get; init; }
}
