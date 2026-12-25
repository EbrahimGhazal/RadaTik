using Microsoft.AspNetCore.Http;

namespace RadaTik.Helpers;

public static class ImageUploadRules
{
    public const long MaxImageBytes = 3 * 1024 * 1024; // 3 MB
    /// <summary>حد صورة هوية المشترك (أمامي/خلفي) — كافٍ لصورة واضحة ومناسب للرفع من الجوال.</summary>
    public const long MaxNationalIdImageBytes = 2 * 1024 * 1024; // 2 MB
    public const string MaxImageSizeMessage = "حجم الصورة يجب ألا يتجاوز 3 ميغابايت.";
    public const string MaxReceiptImageSizeMessage = "حجم صورة الإيصال يجب ألا يتجاوز 3 ميغابايت.";
    public const string MaxQrImageSizeMessage = "حجم صورة QR يجب ألا يتجاوز 3 ميغابايت.";
    public const string MaxNetworkLogoSizeMessage = "حجم شعار الشبكة يجب ألا يتجاوز 3 ميغابايت.";
    public const string MaxNationalIdImageSizeMessage = "حجم صورة الهوية يجب ألا يتجاوز 2 ميغابايت.";
    public const string NationalIdImageHint = "JPG أو PNG أو WEBP. الصور الأكبر من 2 ميغابايت تُضغط تلقائياً.";

    public static bool IsTooLarge(IFormFile? file) =>
        file != null && file.Length > MaxImageBytes;

    public static bool IsNationalIdTooLarge(IFormFile? file) =>
        file != null && file.Length > MaxNationalIdImageBytes;

    public const string UnsupportedLogoImageMessage = "صيغة الشعار غير مدعومة. استخدم JPG أو PNG أو WEBP أو GIF.";

    public static bool IsAllowedLogoImage(IFormFile? file)
    {
        if (file == null || file.Length == 0)
        {
            return false;
        }

        string ext = Path.GetExtension(file.FileName);
        return ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".webp", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".gif", StringComparison.OrdinalIgnoreCase);
    }
}
