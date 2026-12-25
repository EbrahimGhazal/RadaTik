using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;

namespace RadaTik.Services.CustomerService;

public sealed partial class CustomerServiceAiEmployeeService
{
    public async Task<CustomerServiceActionResult> SuggestReplyForStaffAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        CancellationToken ct = default)
    {
        List<int> networkScope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);
        CustomerServiceConversation? conv = await db.CustomerServiceConversations
            .Include(c => c.Client)!.ThenInclude(c => c!.Profile)
            .FirstOrDefaultAsync(c => c.Id == conversationId && networkScope.Contains(c.NetworkId), ct);
        if (conv == null)
        {
            return new CustomerServiceActionResult { Ok = false, Message = "المحادثة غير موجودة" };
        }

        NetworkCustomerServiceSettings settings = await GetOrCreateCompanySettingsAsync(networkId, ct);
        string? apiKey = ResolveApiKey(settings);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new CustomerServiceActionResult { Ok = false, Message = "مفتاح API غير متوفر للاقتراح" };
        }

        int companyId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        await aiTeam.EnsureSeededAsync(companyId, ct);
        NetworkCustomerServiceAiAgent? copilot = await db.NetworkCustomerServiceAiAgents.AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.NetworkId == companyId
                     && a.Role == CustomerServiceAiAgentRole.InternalCopilot
                     && a.IsEnabled,
                ct);

        string knowledge = await aiTeam.BuildKnowledgeBlockAsync(
            companyId,
            role: copilot?.Role ?? CustomerServiceAiAgentRole.InternalCopilot,
            ct: ct);
        string contextCard = await BuildContextCardAsync(conv, ct);
        List<(string Role, string Content)> history = await LoadRecentHistoryAsync(conv.Id, ct);
        string lastCustomer = history.LastOrDefault(h => h.Role == "user").Content
            ?? "اقترح رداً مناسباً بناءً على سياق المحادثة.";

        AiDecision decision;
        try
        {
            decision = await CallLlmAsync(
                settings, copilot, knowledge, apiKey, contextCard, history, lastCustomer,
                forStaffCopilot: true, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Copilot suggest failed for conversation {Id}", conversationId);
            return new CustomerServiceActionResult { Ok = false, Message = "تعذر توليد الاقتراح الآن" };
        }

        string replyBody = string.IsNullOrWhiteSpace(decision.Reply)
            ? "يمكنني متابعة طلبك فوراً. هل توضّح التفاصيل؟"
            : Truncate(decision.Reply.Trim(), 3500);

        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = conv.Id,
            Author = CustomerServiceMessageAuthor.System,
            Body = "[اقتراح للموظف — غير مُرسل]\n" + replyBody,
            SuggestedAction = "copilot",
            AiAgentId = copilot?.Id,
            CreatedAtUtc = DateTime.UtcNow
        });
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await aiTeam.IncrementMetricAsync(companyId, m => m.CopilotSuggestions++, ct);

        using IServiceScope scope = scopeFactory.CreateScope();
        ICustomerServiceAssistantService assistant =
            scope.ServiceProvider.GetRequiredService<ICustomerServiceAssistantService>();

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم إضافة اقتراح رد للموظف",
            ConversationId = conv.Id,
            Detail = await assistant.GetConversationAsync(networkId, conversationId, ct)
        };
    }

    public async Task<CustomerServiceVoiceTranscriptResult> TranscribeAudioAsync(
        int networkId,
        Stream audioStream,
        string fileName,
        string contentType,
        CancellationToken ct = default)
    {
        NetworkCustomerServiceSettings settings = await GetOrCreateCompanySettingsAsync(networkId, ct);
        if (!settings.AiVoiceChatEnabled)
        {
            return new CustomerServiceVoiceTranscriptResult
            {
                Ok = false,
                Message = "المحادثة الصوتية غير مفعّلة في إعدادات خدمة العملاء"
            };
        }

        string? apiKey = ResolveApiKey(settings);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new CustomerServiceVoiceTranscriptResult { Ok = false, Message = "مفتاح API غير متوفر للتفريغ الصوتي" };
        }

        CustomerServiceAiOptions global = globalOptions.Value;
        string baseUrl = (settings.AiApiBaseUrl ?? global.BaseUrl ?? "https://api.openai.com/v1").TrimEnd('/');
        HttpClient client = httpClientFactory.CreateClient("CustomerServiceAi");

        using var form = new MultipartFormDataContent();
        StreamContent fileContent = new(audioStream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(
            string.IsNullOrWhiteSpace(contentType) ? "audio/webm" : contentType);
        string safeName = string.IsNullOrWhiteSpace(fileName) ? "voice.webm" : Path.GetFileName(fileName);
        form.Add(fileContent, "file", safeName);
        form.Add(new StringContent("whisper-1"), "model");
        form.Add(new StringContent("ar"), "language");

        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/audio/transcriptions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Content = form;

        try
        {
            using HttpResponseMessage resp = await client.SendAsync(req, ct);
            string raw = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                logger.LogWarning("Voice transcription failed HTTP {Code}: {Body}", (int)resp.StatusCode, Truncate(raw, 240));
                return new CustomerServiceVoiceTranscriptResult
                {
                    Ok = false,
                    Message = "تعذر تفريغ الصوت. تحقق من مفتاح API ودعم التفريغ."
                };
            }

            using JsonDocument doc = JsonDocument.Parse(raw);
            string transcript = doc.RootElement.TryGetProperty("text", out JsonElement textEl)
                ? (textEl.GetString() ?? string.Empty).Trim()
                : string.Empty;
            if (transcript.Length == 0)
            {
                return new CustomerServiceVoiceTranscriptResult
                {
                    Ok = false,
                    Message = "لم يُفهم الكلام من التسجيل. أعد المحاولة بوضوح أقرب للميكروفون."
                };
            }

            return new CustomerServiceVoiceTranscriptResult
            {
                Ok = true,
                Message = "تم التفريغ",
                Transcript = Truncate(transcript, 3500)
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Voice transcription exception");
            return new CustomerServiceVoiceTranscriptResult { Ok = false, Message = "فشل التفريغ الصوتي مؤقتاً" };
        }
    }

    public async Task<CustomerServiceVoiceAudioResult> SynthesizeReplyAudioAsync(
        int networkId,
        string text,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new CustomerServiceVoiceAudioResult { Ok = false, Message = "لا يوجد نص لتحويله لصوت" };
        }

        NetworkCustomerServiceSettings settings = await GetOrCreateCompanySettingsAsync(networkId, ct);
        string? apiKey = ResolveApiKey(settings);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new CustomerServiceVoiceAudioResult { Ok = false, Message = "مفتاح API غير متوفر لتوليد الصوت" };
        }

        try
        {
            (byte[] audio, string mime) = await SynthesizeSpeechAsync(settings, apiKey, text, ct);
            return new CustomerServiceVoiceAudioResult
            {
                Ok = true,
                Message = "تم توليد الصوت",
                Audio = audio,
                Mime = mime
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "TTS for inbox voice chat failed");
            return new CustomerServiceVoiceAudioResult
            {
                Ok = false,
                Message = "تعذر توليد الرد الصوتي (النصوص ما زالت ظاهرة في المحادثة)"
            };
        }
    }

    public async Task<CustomerServiceActionResult> GenerateMikroTikScriptForDraftAsync(
        int networkId,
        int draftId,
        CancellationToken ct = default)
    {
        CustomerServiceMikroTikScriptDraft? draft = await mikroTikScripts.GetAsync(networkId, draftId, ct);
        if (draft == null)
        {
            return new CustomerServiceActionResult { Ok = false, Message = "المسودة غير موجودة." };
        }

        if (draft.Status is MikroTikScriptDraftStatus.Ready or MikroTikScriptDraftStatus.Discarded)
        {
            return new CustomerServiceActionResult
            {
                Ok = false,
                Message = "المسودة معتمدة أو مرفوضة — لا يمكن إعادة التوليد تلقائياً."
            };
        }

        NetworkCustomerServiceSettings? settings = await LoadCompanySettingsAsync(networkId, ct);
        if (settings is not { AiEmployeeEnabled: true })
        {
            return new CustomerServiceActionResult { Ok = false, Message = "موظف AI غير مفعّل لهذه الشبكة." };
        }

        string? apiKey = ResolveApiKey(settings);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new CustomerServiceActionResult { Ok = false, Message = "مفتاح API غير متوفر لتوليد السكربت." };
        }

        int companyId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        NetworkCustomerServiceAiAgent? lead = await aiTeam.ResolveEnabledAgentByRoleAsync(
            companyId, CustomerServiceAiAgentRole.MikroTikScriptLead, ct);
        if (lead == null)
        {
            return new CustomerServiceActionResult
            {
                Ok = false,
                Message = "ريان AI (كاتب سكربت MikroTik) غير مفعّل — فعّله من إعدادات فريق AI."
            };
        }

        string userPrompt =
            "اطلب صياغة سكربت RouterOS كامل للنسخ اليدوي فقط (draft_mikrotik_script).\n" +
            $"الموديل: {draft.BoardModel}\n" +
            $"RouterOS: {draft.RouterOsMajor}\n" +
            $"العنوان: {draft.RequestTitle}\n" +
            $"التفاصيل:\n{draft.RequestDetail}\n" +
            (string.IsNullOrWhiteSpace(draft.Assumptions)
                ? ""
                : $"افتراضات:\n{draft.Assumptions}\n") +
            "أعد JSON مع action=draft_mikrotik_script وscript أوامر RouterOS حقيقية (ليس تعليق انتظار). " +
            "ممنوع التنفيذ على الجهاز أو API حي.";

        string contextCard =
            $"طلب مسودة MikroTik #{draft.Id}\n" +
            $"Board={draft.BoardModel} ROS={draft.RouterOsMajor}\n" +
            "المصدر: نموذج سكربتات MikroTik (ليس محادثة عميل).";

        try
        {
            string knowledge = await aiTeam.BuildKnowledgeBlockAsync(companyId, lead.Role, ct);
            AiDecision decision = await CallLlmAsync(
                settings,
                lead,
                knowledge,
                apiKey,
                contextCard,
                Array.Empty<(string Role, string Content)>(),
                userPrompt,
                forStaffCopilot: false,
                ct);

            string? script = decision.Script?.Trim();
            if (string.IsNullOrWhiteSpace(script) || script.Length < 20
                || script.Contains("بانتظار مسودة ريان", StringComparison.Ordinal))
            {
                return new CustomerServiceActionResult
                {
                    Ok = false,
                    Message = Truncate(
                        "ريان لم يُرجع سكربت كافياً. " + (decision.Reply ?? decision.Reason ?? ""),
                        500)
                };
            }

            CustomerServiceMikroTikScriptDraft saved = await mikroTikScripts.SaveLeadDraftAsync(
                new SaveMikroTikLeadDraftCommand
                {
                    NetworkId = companyId,
                    DraftId = draft.Id,
                    ConversationId = draft.ConversationId,
                    AiAgentId = lead.Id,
                    BoardModel = FirstNonEmpty(decision.BoardModel, draft.BoardModel) ?? draft.BoardModel,
                    RouterOsMajor = ParseRouterOsMajor(decision.RouterOsVersion, null) ?? draft.RouterOsMajor,
                    RequestTitle = FirstNonEmpty(decision.Headline, draft.RequestTitle) ?? draft.RequestTitle,
                    RequestDetail = draft.RequestDetail,
                    Assumptions = FirstNonEmpty(decision.Assumptions, draft.Assumptions),
                    ScriptBody = script,
                    ExtraWarnings = decision.Warnings
                }, ct);

            // مراجعة وسام تلقائياً بعد المسودة حتى يظهر السكربت جاهزاً لخطوة إقرار المدير
            NetworkCustomerServiceAiAgent? reviewer = await aiTeam.ResolveEnabledAgentByRoleAsync(
                companyId, CustomerServiceAiAgentRole.MikroTikScriptReviewer, ct);
            if (reviewer != null)
            {
                try
                {
                    string reviewPrompt =
                        $"راجع مسودة سكربت MikroTik #{saved.Id} وأعد action=review_mikrotik_script.\n" +
                        $"الموديل: {saved.BoardModel} · ROS {saved.RouterOsMajor}\n" +
                        $"الطلب:\n{saved.RequestDetail}\n\n" +
                        $"السكربت:\n{saved.ScriptBody}\n\n" +
                        (string.IsNullOrWhiteSpace(saved.Warnings) ? "" : $"تحذيرات ثابتة:\n{saved.Warnings}\n");

                    AiDecision reviewDecision = await CallLlmAsync(
                        settings,
                        reviewer,
                        await aiTeam.BuildKnowledgeBlockAsync(companyId, reviewer.Role, ct),
                        apiKey,
                        contextCard,
                        Array.Empty<(string Role, string Content)>(),
                        reviewPrompt,
                        forStaffCopilot: false,
                        ct);

                    await mikroTikScripts.ApplyReviewAsync(
                        new ReviewMikroTikScriptCommand
                        {
                            NetworkId = companyId,
                            DraftId = saved.Id,
                            AiAgentId = reviewer.Id,
                            Verdict = reviewDecision.Verdict ?? "needs_changes",
                            ReviewNotes = FirstNonEmpty(reviewDecision.ReviewNotes, reviewDecision.Reply, reviewDecision.Reason)
                        }, ct);
                }
                catch (Exception rex)
                {
                    logger.LogWarning(rex, "Auto MikroTik review failed for draft {DraftId}", saved.Id);
                }
            }

            return new CustomerServiceActionResult
            {
                Ok = true,
                Message = $"تم توليد سكربت #{saved.Id} بواسطة {lead.DisplayName} وحفظه للمراجعة."
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "GenerateMikroTikScriptForDraft failed for draft {DraftId}", draftId);
            return new CustomerServiceActionResult
            {
                Ok = false,
                Message = "تعذّر توليد السكربت: " + Truncate(ex.Message, 300)
            };
        }
    }

    private async Task TrySendExternalAsync(
        CustomerServiceConversation conv,
        NetworkCustomerServiceSettings csSettings,
        string replyBody,
        CancellationToken ct)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(conv.NetworkId, ct);
        NetworkClientRenewalReminderSettings? channels = await db.NetworkClientRenewalReminderSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.NetworkId == companyId, ct);
        if (channels == null)
        {
            return;
        }

        if (conv.Channel == CustomerServiceChannel.Telegram
            || (!string.IsNullOrWhiteSpace(conv.Client?.TelegramChatId) && csSettings.OutboundTelegramEnabled))
        {
            string? chatId = conv.ExternalThreadId;
            if (string.IsNullOrWhiteSpace(chatId))
            {
                chatId = conv.Client?.TelegramChatId;
            }

            if (!string.IsNullOrWhiteSpace(channels.TelegramBotToken) && !string.IsNullOrWhiteSpace(chatId))
            {
                (bool ok, string? error) r = await outbound.SendTelegramAsync(
                    channels.TelegramBotToken!, chatId!, replyBody, ct);
                db.CustomerServiceMessages.Add(new CustomerServiceMessage
                {
                    ConversationId = conv.Id,
                    Author = CustomerServiceMessageAuthor.System,
                    Body = r.ok ? "أُرسل رد موظف AI عبر تيليغرام." : $"فشل إرسال تيليغرام: {r.error}",
                    CreatedAtUtc = DateTime.UtcNow
                });
                if (r.ok)
                {
                    conv.Channel = CustomerServiceChannel.Telegram;
                    conv.ExternalThreadId = chatId;
                }

                await db.SaveChangesAsync(ct);
                return;
            }
        }

        if ((conv.Channel == CustomerServiceChannel.WhatsApp || csSettings.OutboundWhatsAppEnabled)
            && !string.IsNullOrWhiteSpace(channels.WhatsAppApiUrl))
        {
            string phone = DigitsOnly(conv.ExternalThreadId);
            if (phone.Length == 0)
            {
                phone = DigitsOnly(conv.Client?.PhoneNumber);
            }

            string from = DigitsOnly(csSettings.AiWhatsAppFromNumber);
            if (from.Length == 0)
            {
                from = DigitsOnly(channels.WhatsAppDisplayNumber);
            }

            if (phone.Length > 0)
            {
                bool anyOk = false;
                string notes = "";

                if (csSettings.AiVoiceRepliesEnabled)
                {
                    string? apiKey = ResolveApiKey(csSettings);
                    if (!string.IsNullOrWhiteSpace(apiKey))
                    {
                        try
                        {
                            (byte[] audio, string mime) = await SynthesizeSpeechAsync(
                                csSettings, apiKey, replyBody, ct);
                            (bool vok, string? verr) = await outbound.SendWhatsAppVoiceViaWebhookAsync(
                                channels.WhatsAppApiUrl!,
                                channels.WhatsAppApiAuthorizationHeader,
                                phone,
                                from.Length > 0 ? from : null,
                                audio,
                                mime,
                                captionText: replyBody,
                                bodyTemplate: channels.WhatsAppApiBodyTemplate,
                                cancellationToken: ct);
                            anyOk = vok;
                            notes = vok
                                ? "أُرسل رد صوتي لموظف AI عبر واتساب."
                                : $"فشل الرد الصوتي على واتساب: {verr}";
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning(ex, "WhatsApp TTS failed");
                            notes = "تعذر توليد الصوت؛ سيُرسل نصاً.";
                        }
                    }
                }

                if (!anyOk)
                {
                    (bool ok, string? error) r = await outbound.SendWhatsAppViaWebhookAsync(
                        channels.WhatsAppApiUrl!,
                        channels.WhatsAppApiAuthorizationHeader,
                        phone,
                        replyBody,
                        channels.WhatsAppApiBodyTemplate,
                        fromNumberDigits: from.Length > 0 ? from : null,
                        cancellationToken: ct);
                    anyOk = r.ok;
                    notes = string.IsNullOrWhiteSpace(notes)
                        ? (r.ok ? "أُرسل رد موظف AI عبر واتساب." : $"فشل إرسال واتساب: {r.error}")
                        : notes + (r.ok ? " ثم أُرسل النص." : $" وفشل النص أيضاً: {r.error}");
                }

                db.CustomerServiceMessages.Add(new CustomerServiceMessage
                {
                    ConversationId = conv.Id,
                    Author = CustomerServiceMessageAuthor.System,
                    Body = notes,
                    CreatedAtUtc = DateTime.UtcNow
                });
                if (anyOk)
                {
                    conv.Channel = CustomerServiceChannel.WhatsApp;
                    conv.ExternalThreadId = phone;
                }

                await db.SaveChangesAsync(ct);
            }
        }
    }

    private async Task<(byte[] Audio, string Mime)> SynthesizeSpeechAsync(
        NetworkCustomerServiceSettings settings,
        string apiKey,
        string text,
        CancellationToken ct)
    {
        CustomerServiceAiOptions global = globalOptions.Value;
        string baseUrl = (settings.AiApiBaseUrl ?? global.BaseUrl ?? "https://api.openai.com/v1").TrimEnd('/');
        // أصوات OpenAI: أنثى ≈ nova ، ذكر ≈ onyx
        AiEmployeeGender gender = settings.AiGender;
        string voice = gender == AiEmployeeGender.Male ? "onyx" : "nova";
        string speak = Truncate(text.Trim(), 900);
        HttpClient client = httpClientFactory.CreateClient("CustomerServiceAi");

        foreach (string model in new[] { "gpt-4o-mini-tts", "tts-1" })
        {
            var payload = new Dictionary<string, string>
            {
                ["model"] = model,
                ["input"] = speak,
                ["voice"] = voice,
                ["response_format"] = "mp3"
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/audio/speech");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using HttpResponseMessage resp = await client.SendAsync(req, ct);
            byte[] bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            if (resp.IsSuccessStatusCode && bytes.Length > 0)
            {
                return (bytes, "audio/mpeg");
            }

            if (model == "tts-1")
            {
                string err = Encoding.UTF8.GetString(bytes);
                throw new InvalidOperationException($"TTS HTTP {(int)resp.StatusCode}: {Truncate(err, 200)}");
            }
        }

        throw new InvalidOperationException("TTS failed");
    }

}
