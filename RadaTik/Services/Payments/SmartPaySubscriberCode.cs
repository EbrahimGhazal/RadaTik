using System.Text;

namespace RadaTik.Services.Payments;

/// <summary>
/// كود دفع ثابت لكل مشترك: دليل الشركة (أرقام) + رقم الجوال (أرقام فقط).
/// سهل الحفظ ولا يحتوي رموزاً.
/// </summary>
public static class SmartPaySubscriberCode
{
    public static string Build(int companyNetworkId, string? phoneNumber, int clientId)
    {
        string company = Math.Abs(companyNetworkId).ToString();
        string phone = NormalizePhoneDigits(phoneNumber);
        string suffix = Math.Abs(clientId).ToString();
        if (string.IsNullOrEmpty(phone))
        {
            // بدون جوال: دليل الشركة + رقم المشترك (أرقام فقط)
            phone = suffix.PadLeft(6, '0');
            string bare = company + phone;
            return bare.Length <= 32 ? bare : bare[..32];
        }

        // شركة + جوال + لاحقة ClientId لتمييز مشتركيْن بنفس الرقم داخل الشركة
        string code = company + phone + suffix;
        return code.Length <= 32 ? code : code[..32];
    }

    public static string NormalizePhoneDigits(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        StringBuilder sb = new(phone.Length);
        foreach (char c in phone)
        {
            if (char.IsDigit(c))
            {
                sb.Append(c);
            }
        }

        string digits = sb.ToString();
        if (digits.StartsWith("963", StringComparison.Ordinal) && digits.Length >= 12)
        {
            digits = "0" + digits[3..];
        }
        else if (digits.Length == 9 && digits.StartsWith('9'))
        {
            digits = "0" + digits;
        }

        return digits;
    }
}
