using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.CustomerService;
using RadaTik.ViewModels.CustomerService;

namespace RadaTik.Controllers;

/// <summary>
/// منطق مساعد خدمة العملاء — يُغلَّف بمناطق الموظف ومدير الشركة.
/// المسار الجذري /CustomerService يبقى محمياً حتى لا يتجاوز صلاحيات المنطقة.
/// </summary>
[Authorize]
public partial class CustomerServiceController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPermissionService _permissionService;
    private readonly ICustomerServiceAssistantService _assistant;
    private readonly ICustomerServiceOpsService _ops;
    private readonly ICustomerServiceAiTeamService _aiTeam;
    private readonly ICustomerServiceAiEmployeeService _aiEmployee;
    private readonly ICustomerServiceSocialPostService _socialPosts;
    private readonly ICustomerServiceAiTechnicalReportService _technicalReports;
    private readonly ICustomerServiceAiStudyReportService _studyReports;
    private readonly ICustomerServiceMikroTikScriptService _mikroTikScripts;
    private readonly ICustomerServiceAiWorkforceService _workforce;
    private readonly ICustomerServiceAiReportService _aiReport;
    private readonly ICustomerServiceAiDeskService _aiDesk;
    private readonly ICustomerServiceAiCurriculumTrainingService _curriculumTraining;
    private readonly ICustomerServiceSettingsSaveService _settingsSave;

    public CustomerServiceController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IPermissionService permissionService,
        ICustomerServiceAssistantService assistant,
        ICustomerServiceOpsService ops,
        ICustomerServiceAiTeamService aiTeam,
        ICustomerServiceAiEmployeeService aiEmployee,
        ICustomerServiceSocialPostService socialPosts,
        ICustomerServiceAiTechnicalReportService technicalReports,
        ICustomerServiceAiStudyReportService studyReports,
        ICustomerServiceMikroTikScriptService mikroTikScripts,
        ICustomerServiceAiWorkforceService workforce,
        ICustomerServiceAiReportService aiReport,
        ICustomerServiceAiDeskService aiDesk,
        ICustomerServiceAiCurriculumTrainingService curriculumTraining,
        ICustomerServiceSettingsSaveService settingsSave)
    {
        _db = db;
        _userManager = userManager;
        _permissionService = permissionService;
        _assistant = assistant;
        _ops = ops;
        _aiTeam = aiTeam;
        _aiEmployee = aiEmployee;
        _socialPosts = socialPosts;
        _technicalReports = technicalReports;
        _studyReports = studyReports;
        _mikroTikScripts = mikroTikScripts;
        _workforce = workforce;
        _aiReport = aiReport;
        _aiDesk = aiDesk;
        _curriculumTraining = curriculumTraining;
        _settingsSave = settingsSave;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? status, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction("Index", "Dashboard");
        }

        ViewData["Title"] = "مساعد خدمة العملاء";
        ViewBag.StatusFilter = status ?? "active";
        ViewBag.WaitingCount = await _assistant.CountWaitingHumanAsync(networkId.Value, ct);
        ViewBag.DailySummary = await _ops.BuildDailySummaryAsync(networkId.Value, ct);
        ViewBag.AiKpi = (await _aiTeam.GetTeamSnapshotAsync(networkId.Value, ct)).Kpi;
        IReadOnlyList<CustomerServiceInboxItem> inbox = await _assistant.ListInboxAsync(networkId.Value, status, ct);
        return View("~/Views/CustomerService/Index.cshtml", inbox);
    }

    [HttpGet]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة.";
            return RedirectToAction(nameof(Index));
        }

        NetworkCustomerServiceSettings settings = await _ops.GetOrCreateSettingsAsync(networkId.Value, ct);
        ViewBag.HasAiApiKey = !string.IsNullOrWhiteSpace(settings.AiApiKey);
        settings.AiApiKey = null; // لا تعرض المفتاح في الصفحة
        ViewBag.AiTeam = await _aiTeam.GetTeamSnapshotAsync(networkId.Value, ct);
        ViewData["Title"] = "إعدادات مساعد خدمة العملاء";
        return View("~/Views/CustomerService/Settings.cshtml", settings);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(
        NetworkCustomerServiceSettings model,
        CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة.";
            return RedirectToAction(nameof(Index));
        }

        IFormCollection form = Request.Form;
        _settingsSave.ApplyForm(model, form, out CustomerServiceSettingsFormPayload payload);
        CustomerServiceSettingsSaveResult saveResult =
            await _settingsSave.SaveFullAsync(networkId.Value, model, payload, ct);

        if (!string.IsNullOrWhiteSpace(saveResult.ErrorMessage))
        {
            TempData["Error"] = saveResult.ErrorMessage;
        }
        else
        {
            TempData["Success"] = saveResult.SuccessMessage;
        }

        return RedirectToAction(nameof(Settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RunProactiveNow(CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        await _ops.RunBackgroundCycleAsync(ct);
        TempData["Success"] = "تم تشغيل دورة التوعية والملخص الآن.";
        return RedirectToAction(nameof(Settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SuggestReply(int id, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _aiEmployee.SuggestReplyForStaffAsync(
            networkId.Value, id, user.Id, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Conversation), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendOutbound(
        int id,
        CustomerServiceChannel channel,
        string? body,
        CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _ops.SendOutboundAsync(
            networkId.Value, id, user.Id, channel, body, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Conversation), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> WaitingCount(CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Json(new { count = 0 });
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Json(new { count = 0 });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return Json(new { count = 0 });
        }

        int count = await _assistant.CountWaitingHumanAsync(networkId.Value, ct);
        return Json(new { count });
    }

    [HttpGet]
    public async Task<IActionResult> Conversation(int id, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceConversationDetail? detail = await _assistant.GetConversationAsync(networkId.Value, id, ct);
        if (detail == null)
        {
            TempData["Error"] = "المحادثة غير موجودة.";
            return RedirectToAction(nameof(Index));
        }

        ViewData["Title"] = $"محادثة #{id}";
        return View("~/Views/CustomerService/Conversation.cshtml", detail);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(string? subject, string? contact, string? note, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة.";
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _assistant.StartConversationAsync(
            networkId.Value, user.Id, subject, contact, note, ct);

        if (!result.Ok || !result.ConversationId.HasValue)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = result.Message;
        return RedirectToAction(nameof(Conversation), new { id = result.ConversationId.Value });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(int id, string body, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _assistant.PostEmployeeMessageAsync(
            networkId.Value, id, user.Id, body, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Conversation), new { id });
    }

    /// <summary>تسجيل صوتي → تفريغ → رد AI (+ صوت اختياري).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(12_000_000)]
    public async Task<IActionResult> VoiceSend(int id, IFormFile? audio, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return Json(new { ok = false, message = "لا توجد شبكة" });
        }

        if (audio is null || audio.Length == 0)
        {
            return Json(new { ok = false, message = "لم يُستلم تسجيل صوتي" });
        }

        await using Stream stream = audio.OpenReadStream();
        CustomerServiceVoiceTranscriptResult transcript = await _aiEmployee.TranscribeAudioAsync(
            networkId.Value,
            stream,
            audio.FileName,
            audio.ContentType,
            ct);
        if (!transcript.Ok || string.IsNullOrWhiteSpace(transcript.Transcript))
        {
            return Json(new { ok = false, message = transcript.Message });
        }

        CustomerServiceActionResult turn = await _assistant.PostEmployeeMessageAsync(
            networkId.Value, id, user.Id, transcript.Transcript, ct);
        if (!turn.Ok)
        {
            return Json(new
            {
                ok = false,
                message = turn.Message,
                transcript = transcript.Transcript
            });
        }

        string? replyText = turn.Detail?.Messages
            .LastOrDefault(m => m.Author == CustomerServiceMessageAuthor.Assistant)
            ?.Body;
        string? audioBase64 = null;
        string? audioMime = null;
        if (!string.IsNullOrWhiteSpace(replyText))
        {
            string speak = replyText.StartsWith("[مسودة", StringComparison.Ordinal)
                ? replyText.Replace("[مسودة للمراجعة]\n", string.Empty, StringComparison.Ordinal)
                : replyText;
            CustomerServiceVoiceAudioResult tts = await _aiEmployee.SynthesizeReplyAudioAsync(
                networkId.Value, speak, ct);
            if (tts.Ok && tts.Audio is { Length: > 0 })
            {
                audioBase64 = Convert.ToBase64String(tts.Audio);
                audioMime = tts.Mime;
            }
        }

        return Json(new
        {
            ok = true,
            message = turn.Message,
            transcript = transcript.Transcript,
            reply = replyText,
            audioBase64,
            audioMime,
            redirectUrl = Url.Action(nameof(Conversation), new { id })
        });
    }
}
