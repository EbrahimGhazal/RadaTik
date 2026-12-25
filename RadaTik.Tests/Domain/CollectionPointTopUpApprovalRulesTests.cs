using RadaTik.Domain.Common;
using RadaTik.Domain.Funding;
using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class CollectionPointTopUpApprovalRulesTests
{
    [Fact]
    public void CanApprove_PendingWithReceipt_Succeeds()
    {
        CollectionPointTopUpRequest request = PendingSystemAdmin();
        request.ReferenceNumber = "REF-1";
        request.ReceiptImagePath = "/uploads/r.png";

        ServiceResult result = CollectionPointTopUpApprovalRules.CanApprove(request);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void CanApprove_MissingReceipt_Fails()
    {
        CollectionPointTopUpRequest request = PendingSystemAdmin();
        request.ReferenceNumber = null;
        request.ReceiptImagePath = "/uploads/r.png";

        ServiceResult result = CollectionPointTopUpApprovalRules.CanApprove(request);

        Assert.False(result.IsSuccess);
        Assert.Contains("الإيصال", result.ErrorMessage);
    }

    [Fact]
    public void CanReject_CompanyTarget_Fails()
    {
        CollectionPointTopUpRequest request = PendingSystemAdmin();
        request.RequestTargetType = CollectionPointTopUpTarget.CompanyManager;

        ServiceResult result = CollectionPointTopUpApprovalRules.CanReject(request);

        Assert.False(result.IsSuccess);
        Assert.Contains("مدير الشركة", result.ErrorMessage);
    }

    [Fact]
    public void IsCashPayment_WhenCashMethod_ReturnsTrue()
    {
        Assert.True(CollectionPointTopUpApprovalRules.IsCashPayment(new PaymentMethod { IsCash = true }));
        Assert.False(CollectionPointTopUpApprovalRules.IsCashPayment(new PaymentMethod { IsCash = false }));
        Assert.False(CollectionPointTopUpApprovalRules.IsCashPayment(null));
    }

    private static CollectionPointTopUpRequest PendingSystemAdmin() => new()
    {
        Id = 1,
        Amount = 1000m,
        Status = CollectionPointTopUpStatus.Pending,
        RequestTargetType = CollectionPointTopUpTarget.SystemAdmin,
        RequestedAt = DateTime.Now
    };
}
