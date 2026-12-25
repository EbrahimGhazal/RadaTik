using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.ViewModels.Approvals;

public sealed class EmployeeApprovalDetailsViewModel
{
    public int RequestId { get; init; }

    public string ActionLabel { get; init; } = "طلب موافقة";

    public string KindClass { get; init; } = "unknown";

    public string KindIcon { get; init; } = "fas fa-clipboard-check";

    public EmployeeApprovalRequestKind Kind { get; init; }

    public bool IsSector { get; init; }

    public bool IsPending { get; init; }

    public string StatusLabel { get; init; } = "معلّق";

    public string EmployeeName { get; init; } = "موظف";

    public DateTime RequestedAt { get; init; }

    public decimal AmountSyp { get; init; }

    public string NetworkName { get; init; } = "—";

    public int EntityId { get; init; }

    public IReadOnlyList<ApprovalFactRow> RequestFacts { get; init; } = Array.Empty<ApprovalFactRow>();

    public IReadOnlyList<ApprovalFactRow> ClientFacts { get; init; } = Array.Empty<ApprovalFactRow>();

    public IReadOnlyList<ApprovalFactRow> ReceiverFacts { get; init; } = Array.Empty<ApprovalFactRow>();

    public IReadOnlyList<ApprovalFactRow> SectorFacts { get; init; } = Array.Empty<ApprovalFactRow>();

    public string? ClientDetailsUrl { get; init; }

    public string? ReceiverDetailsUrl { get; init; }

    public string? SectorDetailsUrl { get; init; }
}

public sealed class ApprovalFactRow
{
    public required string Label { get; init; }

    public required string Value { get; init; }

    public string? PreviousValue { get; init; }

    public bool IsChanged { get; init; }
}
