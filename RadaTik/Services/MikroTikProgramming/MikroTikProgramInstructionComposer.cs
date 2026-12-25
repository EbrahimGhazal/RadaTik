using System.Text;
using RadaTik.Domain.MikroTikProgramming;

namespace RadaTik.Services.MikroTikProgramming;

public static class MikroTikProgramInstructionComposer
{
    public static string Compose(MikroTikProgramIntent intent, MikroTikScenarioDefinition scenario)
    {
        var sb = new StringBuilder();
        sb.AppendLine("تعليمات التنفيذ داخل MikroTik فقط");
        sb.AppendLine("المنصة لا تتصل بالراوتر ولا تعدّل إعداداته.");
        sb.AppendLine();
        sb.AppendLine("1) راجع السكربت كاملاً: الواجهات، العناوين، ومجمعات PPPoE/Hotspot.");
        sb.AppendLine("2) من Winbox افتح Files ثم خذ نسخة احتياطية، أو نفّذ: /export file=before-radatik");
        if (intent.TargetMode == MikroTikProgramTargetMode.Existing)
        {
            sb.AppendLine("3) هذا جهاز قائم. لا تستورد بناءً كاملاً على سيرفر فيه مشتركون قبل مراجعة كل قسم.");
        }
        else
        {
            sb.AppendLine("3) للجهاز الجديد: ارفع الملف ثم نفّذ /import file-name=اسم-الملف.rsc");
        }

        sb.AppendLine("4) يمكن أيضاً لصق السكربت في Terminal على دفعات: WAN ثم الجسر ثم الخدمة ثم الجدار.");
        sb.AppendLine("5) بعد الاستيراد تحقق حسب السيناريو:");

        if (scenario.Key is MikroTikScenarioKeys.PppoeServer or MikroTikScenarioKeys.IspEdge || intent.EnablePppoe)
        {
            sb.AppendLine("   - /interface pppoe-server server print");
            sb.AppendLine("   - /ppp profile print");
            sb.AppendLine("   - /ip pool print");
            sb.AppendLine("   - أضف حساب مشترك تجريبي ثم راقب /ppp active print");
            sb.AppendLine("   - لا تشغّل خادم PPPoE على واجهة WAN، ولا تفعّل FastTrack مع حدود السرعة");
        }

        if (scenario.Key is MikroTikScenarioKeys.Hotspot or MikroTikScenarioKeys.IspEdge || intent.EnableHotspot)
        {
            sb.AppendLine("   - /ip hotspot print");
            sb.AppendLine("   - تأكد أن حزمة hotspot مثبتة ومفعّلة");
            sb.AppendLine("   - ارفع login.html إلى مجلد hotspot");
            sb.AppendLine("   - افتح المتصفح من جهاز ضيف وتأكد من ظهور صفحة الدخول");
        }

        sb.AppendLine("   - /ip firewall nat print");
        sb.AppendLine("   - تأكد أن Winbox ما زال يعمل من شبكة الإدارة");
        sb.AppendLine("6) إذا ظهرت مشكلة: أوقف الاستيراد، أعد النسخة الاحتياطية، ولا تكرر /import.");
        sb.AppendLine("7) كلمات المرور النائبة CHANGE-ME يجب استبدالها داخل MikroTik قبل التشغيل.");
        return sb.ToString().TrimEnd();
    }
}
