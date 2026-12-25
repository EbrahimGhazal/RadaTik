using RadaTik.Domain.Common;
using RadaTik.Models;

namespace RadaTik.Domain.Funding;

/// <summary>قواعد أهلية موافقة/رفض تغذية نقطة التحصيل الموجهة لمدير النظام.</summary>
public static class CollectionPointTopUpApprovalRules
{
    public static ServiceResult CanApprove(CollectionPointTopUpRequest request)
    {
        if (request.RequestTargetType != CollectionPointTopUpTarget.SystemAdmin)
        {
            return ServiceResult.Fail("هذا الطلب موجه لمدير الشركة وليس لمدير النظام.");
        }

        if (request.Status != CollectionPointTopUpStatus.Pending)
        {
            return ServiceResult.Fail("الطلب لم يعد معلّقاً.");
        }

        if (string.IsNullOrWhiteSpace(request.ReferenceNumber)
            || string.IsNullOrWhiteSpace(request.ReceiptImagePath))
        {
            return ServiceResult.Fail(
                "لا يمكن الموافقة: الطلب ناقص بيانات الإيصال (رقم المرجع + صورة الإيصال).");
        }

        return ServiceResult.Ok();
    }

    public static ServiceResult CanReject(CollectionPointTopUpRequest request)
    {
        if (request.RequestTargetType != CollectionPointTopUpTarget.SystemAdmin)
        {
            return ServiceResult.Fail("هذا الطلب موجه لمدير الشركة وليس لمدير النظام.");
        }

        if (request.Status != CollectionPointTopUpStatus.Pending)
        {
            return ServiceResult.Fail("الطلب لم يعد معلّقاً.");
        }

        return ServiceResult.Ok();
    }

    public static bool IsCashPayment(PaymentMethod? method) =>
        method != null && method.IsCash;
}
