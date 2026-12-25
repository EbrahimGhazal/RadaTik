using RadaTik.Models;

namespace RadaTik.Services.Clients;

/// <summary>
/// قواعد ظهور مهام التركيب في لوحة الموظف.
/// المشترك المستورد من MikroTik ليس مهمة تركيب — التركيب منجز مسبقاً على السيرفر.
/// موعد التركيب الفعلي = ScheduledInstallationDate إن وُجد، وإلا CreatedDate.
/// </summary>
public static class ClientInstallationTaskRules
{
    public static bool IsOpenInitialSetupStatus(SubscriberInstallationInvoiceStatus status) =>
        status is SubscriberInstallationInvoiceStatus.Draft
            or SubscriberInstallationInvoiceStatus.PendingWalletPayment
            or SubscriberInstallationInvoiceStatus.PartiallyPaid;

    /// <summary>موعد التركيب المعتمد للجدولة والمتأخرات.</summary>
    public static DateTime ResolveDueDate(Client client) =>
        client.ScheduledInstallationDate ?? client.CreatedDate;

    public static DateTime ResolveDueDate(DateTime createdDate, DateTime? scheduledInstallationDate) =>
        scheduledInstallationDate ?? createdDate;

    public static bool CountsAsPendingInstallation(
        DateTime dueDate,
        DateTime referenceDate,
        bool hasOpenInitialSetupInvoice) =>
        hasOpenInitialSetupInvoice && dueDate.Date <= referenceDate.Date;

    public static bool CountsAsScheduledInstallationOn(
        DateTime dueDate,
        DateTime scheduledDate,
        bool hasOpenInitialSetupInvoice) =>
        hasOpenInitialSetupInvoice && dueDate.Date == scheduledDate.Date;
}
