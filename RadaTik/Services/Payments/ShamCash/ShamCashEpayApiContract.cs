namespace RadaTik.Services.Payments.ShamCash;

/// <summary>
/// عقد Electronic Payment API (spec v1.0.0). المصدر المحلي:
/// <c>D:\SkyBeam\ShamCash\sc-epay-api-contract.md</c> — وثيقة PDF الرسمية
/// لم تُحمَّل من الشبكة؛ الحقول مثبتة من ورقة Staging + مواصفات API المعتمدة.
/// </summary>
public static class ShamCashEpayApiContract
{
    public const string SpecVersion = "1.0.0";
    public const string OfficialDocUrl = "https://shamcash.sy/sc-epay-doc.pdf";
    public const string DefaultStagingBaseUrl = "https://dev.shamlogix.tech/services";

    public const string ElectronicPaymentPath = "/api/ElectronicPayment";

    public static class Endpoints
    {
        public const string CreateBill = "createBill";
        public const string GetBillInfo = "getBillInfo";
        public const string RefundBill = "refundBill";
        public const string GetTransactions = "getTransactions";
    }

    public static class ResultCode
    {
        public const int GeneralError = 1000;
        public const int BalanceNotEnough = 1304;
        public const int ReceiverBlocked = 1322;
        public const int EPayCustomError = 1700;
        public const int AgentKeyInvalid = 1701;
        public const int AgentNotActive = 1702;
        public const int BillNotFound = 1703;
        public const int BillNoAlreadyExists = 1704;
        public const int EncryptedDataInvalid = 1705;
        public const int AccountBlocked = 1706;
        public const int OriginBillNotPaid = 1707;
        public const int RefundExceedsBalance = 1708;
        public const int Success = 2500;
    }

    public static class BillStatus
    {
        public const int Pending = 1;
        public const int Refunded = 2;
        public const int Expired = 3;
        public const int Paid = 4;
        public const int PartlyRefunded = 5;
    }

    public static class CurrencyId
    {
        public const int Usd = 1;
        public const int Syp = 2;
    }

    public const int DefaultTokenTtlSeconds = 300;
    public const int DefaultClockSkewSeconds = 60;
    public const int BillLifetimeMinutes = 10;

    public static string EndpointUrl(string baseUrl, string endpoint) =>
        $"{baseUrl.TrimEnd('/')}/{ElectronicPaymentPath.TrimStart('/')}/{endpoint}";
}
