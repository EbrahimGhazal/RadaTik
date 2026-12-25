namespace RadaTik.Services.CustomerService;

public interface ICustomerServiceAiEmployeeService
{
    Task<bool> IsEnabledForNetworkAsync(int selectedOrCompanyNetworkId, CancellationToken ct = default);

    /// <summary>
    /// يولد رد موظف AI (حسب الدور) وينفّذ إجراءات آمنة (صيانة/تحويل) ويرسل للقناة إن لزم.
    /// </summary>
    /// <param name="forcedAgentId">فرض موظف محدد (مكتب المدير) بدل توجيه النيّة.</param>
    /// <param name="contextAddon">سياق إضافي (سلسلة تسلسلية / مساهمات للتنسيق).</param>
    /// <param name="deskMode">تعطيل التحويل البشري والقنوات الخارجية.</param>
    /// <param name="suppressRefer">تجاهل إحالة الزملاء (ترتيب المدير في التسلسل).</param>
    /// <param name="staffFacingSummary">نبرة ملخص للمدير (منسّق / مساعد داخلي).</param>
    Task<CustomerServiceActionResult> HandleCustomerTurnAsync(
        int networkId,
        int conversationId,
        string customerMessage,
        string actorUserId,
        bool sendToExternalChannel,
        CancellationToken ct = default,
        int? forcedAgentId = null,
        string? contextAddon = null,
        bool deskMode = false,
        bool suppressRefer = false,
        bool staffFacingSummary = false);

    /// <summary>اقتراح رد داخلي للموظف (InternalCopilot) دون إرسال للعميل.</summary>
    Task<CustomerServiceActionResult> SuggestReplyForStaffAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        CancellationToken ct = default);

    /// <summary>تفريغ تسجيل صوتي إلى نص (Whisper / audio transcriptions).</summary>
    Task<CustomerServiceVoiceTranscriptResult> TranscribeAudioAsync(
        int networkId,
        Stream audioStream,
        string fileName,
        string contentType,
        CancellationToken ct = default);

    /// <summary>توليد صوت MP3 لرد نصي وفق جنس الموظف المختار.</summary>
    Task<CustomerServiceVoiceAudioResult> SynthesizeReplyAudioAsync(
        int networkId,
        string text,
        CancellationToken ct = default);

    /// <summary>
    /// يطلب من ريان AI صياغة RouterOS لمسودة طلب مسجّلة من النموذج (بدون محادثة مكتب المدير).
    /// </summary>
    Task<CustomerServiceActionResult> GenerateMikroTikScriptForDraftAsync(
        int networkId,
        int draftId,
        CancellationToken ct = default);
}

public sealed class CustomerServiceVoiceTranscriptResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? Transcript { get; init; }
}

public sealed class CustomerServiceVoiceAudioResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = string.Empty;
    public byte[]? Audio { get; init; }
    public string Mime { get; init; } = "audio/mpeg";
}
