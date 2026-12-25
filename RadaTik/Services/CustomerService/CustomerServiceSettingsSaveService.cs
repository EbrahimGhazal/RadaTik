using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using RadaTik.Models;
using RadaTik.ViewModels.CustomerService;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceSettingsSaveService(
    ICustomerServiceOpsService ops,
    ICustomerServiceAiTeamService aiTeam) : ICustomerServiceSettingsSaveService
{
    public void ApplyForm(
        NetworkCustomerServiceSettings model,
        IFormCollection form,
        out CustomerServiceSettingsFormPayload payload)
    {
        ApplySettingsBoolsFromForm(model, form);
        payload = new CustomerServiceSettingsFormPayload
        {
            Agents = ReadAgentRowsFromForm(form),
            Knowledge = ReadKnowledgeRowsFromForm(form),
            NewKnowledge = ReadNewKnowledgeFromForm(form)
        };
    }

    public async Task<CustomerServiceSettingsSaveResult> SaveFullAsync(
        int networkId,
        NetworkCustomerServiceSettings settings,
        CustomerServiceSettingsFormPayload payload,
        CancellationToken ct = default)
    {
        await ops.SaveSettingsAsync(networkId, settings, ct);

        int agentsSaved = 0;
        int agentsFailed = 0;
        int agentsEntitlementFailed = 0;
        foreach (AiAgentSettingsRow row in payload.Agents)
        {
            if (row.Id <= 0)
            {
                continue;
            }

            CustomerServiceAiAllowedActions actions = CustomerServiceAiAllowedActions.None;
            if (row.AllowReply) actions |= CustomerServiceAiAllowedActions.Reply;
            if (row.AllowCreateTicket) actions |= CustomerServiceAiAllowedActions.CreateTicket;
            if (row.AllowHandoff) actions |= CustomerServiceAiAllowedActions.Handoff;
            if (row.AllowCreateSocialPost) actions |= CustomerServiceAiAllowedActions.CreateSocialPost;
            if (row.AllowReferPeer) actions |= CustomerServiceAiAllowedActions.ReferPeer;
            if (row.AllowPublishTechnicalReport) actions |= CustomerServiceAiAllowedActions.PublishTechnicalReport;
            if (row.AllowPublishStudyReport) actions |= CustomerServiceAiAllowedActions.PublishStudyReport;
            if (row.AllowDraftMikroTikScript) actions |= CustomerServiceAiAllowedActions.DraftMikroTikScript;
            if (row.AllowReviewMikroTikScript) actions |= CustomerServiceAiAllowedActions.ReviewMikroTikScript;

            SaveAiAgentResult saveResult = await aiTeam.SaveAgentAsync(networkId, new NetworkCustomerServiceAiAgent
            {
                Id = row.Id,
                DisplayName = row.DisplayName,
                Gender = row.Gender,
                IsEnabled = row.IsEnabled,
                SystemPromptOverride = row.SystemPromptOverride,
                AllowedActions = actions,
                SortOrder = row.SortOrder
            }, ct);

            if (saveResult == SaveAiAgentResult.Saved)
            {
                agentsSaved++;
            }
            else
            {
                agentsFailed++;
                if (saveResult == SaveAiAgentResult.EntitlementRequired)
                {
                    agentsEntitlementFailed++;
                }
            }
        }

        int knowledgeSaved = 0;
        foreach (KnowledgeSettingsRow row in payload.Knowledge)
        {
            if (row.Id <= 0 || string.IsNullOrWhiteSpace(row.Title) || string.IsNullOrWhiteSpace(row.Body))
            {
                continue;
            }

            await aiTeam.SaveKnowledgeAsync(networkId, new NetworkCustomerServiceKnowledgeEntry
            {
                Id = row.Id,
                Title = row.Title,
                Body = row.Body,
                Tags = row.Tags,
                IsEnabled = row.IsEnabled,
                SortOrder = row.SortOrder
            }, ct);
            knowledgeSaved++;
        }

        bool addedKnowledge = false;
        if (payload.NewKnowledge != null
            && !string.IsNullOrWhiteSpace(payload.NewKnowledge.Title)
            && !string.IsNullOrWhiteSpace(payload.NewKnowledge.Body))
        {
            await aiTeam.SaveKnowledgeAsync(networkId, new NetworkCustomerServiceKnowledgeEntry
            {
                Id = 0,
                Title = payload.NewKnowledge.Title!,
                Body = payload.NewKnowledge.Body!,
                Tags = payload.NewKnowledge.Tags,
                IsEnabled = payload.NewKnowledge.IsEnabled,
                SortOrder = 0
            }, ct);
            addedKnowledge = true;
        }

        return new CustomerServiceSettingsSaveResult
        {
            AgentsSaved = agentsSaved,
            AgentsFailed = agentsFailed,
            AgentsEntitlementFailed = agentsEntitlementFailed,
            KnowledgeSaved = knowledgeSaved,
            AddedKnowledge = addedKnowledge
        };
    }

    private static bool IsFormTrue(IFormCollection form, string key)
    {
        if (!form.TryGetValue(key, out StringValues values) || values.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < values.Count; i++)
        {
            string? v = values[i];
            if (string.IsNullOrWhiteSpace(v))
            {
                continue;
            }

            if (string.Equals(v, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(v, "on", StringComparison.OrdinalIgnoreCase)
                || v == "1")
            {
                return true;
            }
        }

        return false;
    }

    private static string? FormString(IFormCollection form, string key)
    {
        if (!form.TryGetValue(key, out StringValues values) || values.Count == 0)
        {
            return null;
        }

        return values[0];
    }

    private static int FormInt(IFormCollection form, string key, int fallback = 0)
    {
        string? raw = FormString(form, key);
        return int.TryParse(raw, out int n) ? n : fallback;
    }

    private static void ApplySettingsBoolsFromForm(NetworkCustomerServiceSettings model, IFormCollection form)
    {
        model.ProactiveOfflineEnabled = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.ProactiveOfflineEnabled));
        model.CreateConversationOnOffline = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.CreateConversationOnOffline));
        model.NotifyStaffOnOffline = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.NotifyStaffOnOffline));
        model.NotifyClientOnOffline = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.NotifyClientOnOffline));
        model.DailySummaryEnabled = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.DailySummaryEnabled));
        model.OutboundTelegramEnabled = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.OutboundTelegramEnabled));
        model.OutboundWhatsAppEnabled = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.OutboundWhatsAppEnabled));
        model.AiEmployeeEnabled = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.AiEmployeeEnabled));
        model.AiAutoReplyOnChannels = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.AiAutoReplyOnChannels));
        model.AiVoiceRepliesEnabled = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.AiVoiceRepliesEnabled));
        model.AiVoiceChatEnabled = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.AiVoiceChatEnabled));
        model.AiDraftModeEnabled = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.AiDraftModeEnabled));
        model.AiAfterHoursOnlyAutoReply = IsFormTrue(form, nameof(NetworkCustomerServiceSettings.AiAfterHoursOnlyAutoReply));
    }

    private static List<AiAgentSettingsRow> ReadAgentRowsFromForm(IFormCollection form)
    {
        var rows = new List<AiAgentSettingsRow>();
        for (int i = 0; ; i++)
        {
            string prefix = $"agents[{i}]";
            if (!form.ContainsKey($"{prefix}.Id"))
            {
                break;
            }

            int genderRaw = FormInt(form, $"{prefix}.Gender", (int)AiEmployeeGender.Female);
            AiEmployeeGender gender = genderRaw == (int)AiEmployeeGender.Male
                ? AiEmployeeGender.Male
                : AiEmployeeGender.Female;
            rows.Add(new AiAgentSettingsRow
            {
                Id = FormInt(form, $"{prefix}.Id"),
                SortOrder = FormInt(form, $"{prefix}.SortOrder"),
                DisplayName = FormString(form, $"{prefix}.DisplayName") ?? "",
                SystemPromptOverride = FormString(form, $"{prefix}.SystemPromptOverride"),
                Gender = gender,
                IsEnabled = IsFormTrue(form, $"{prefix}.IsEnabled"),
                AllowReply = IsFormTrue(form, $"{prefix}.AllowReply"),
                AllowCreateTicket = IsFormTrue(form, $"{prefix}.AllowCreateTicket"),
                AllowHandoff = IsFormTrue(form, $"{prefix}.AllowHandoff"),
                AllowCreateSocialPost = IsFormTrue(form, $"{prefix}.AllowCreateSocialPost"),
                AllowReferPeer = IsFormTrue(form, $"{prefix}.AllowReferPeer"),
                AllowPublishTechnicalReport = IsFormTrue(form, $"{prefix}.AllowPublishTechnicalReport"),
                AllowPublishStudyReport = IsFormTrue(form, $"{prefix}.AllowPublishStudyReport"),
                AllowDraftMikroTikScript = IsFormTrue(form, $"{prefix}.AllowDraftMikroTikScript"),
                AllowReviewMikroTikScript = IsFormTrue(form, $"{prefix}.AllowReviewMikroTikScript")
            });
        }

        return rows;
    }

    private static List<KnowledgeSettingsRow> ReadKnowledgeRowsFromForm(IFormCollection form)
    {
        var rows = new List<KnowledgeSettingsRow>();
        for (int i = 0; ; i++)
        {
            string prefix = $"knowledge[{i}]";
            if (!form.ContainsKey($"{prefix}.Id"))
            {
                break;
            }

            rows.Add(new KnowledgeSettingsRow
            {
                Id = FormInt(form, $"{prefix}.Id"),
                SortOrder = FormInt(form, $"{prefix}.SortOrder"),
                Title = FormString(form, $"{prefix}.Title") ?? "",
                Body = FormString(form, $"{prefix}.Body") ?? "",
                Tags = FormString(form, $"{prefix}.Tags"),
                IsEnabled = IsFormTrue(form, $"{prefix}.IsEnabled")
            });
        }

        return rows;
    }

    private static NewKnowledgeSettingsRow? ReadNewKnowledgeFromForm(IFormCollection form)
    {
        string? title = FormString(form, "newKnowledge.Title");
        string? body = FormString(form, "newKnowledge.Body");
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        return new NewKnowledgeSettingsRow
        {
            Title = title,
            Body = body,
            Tags = FormString(form, "newKnowledge.Tags"),
            IsEnabled = IsFormTrue(form, "newKnowledge.IsEnabled")
        };
    }
}
