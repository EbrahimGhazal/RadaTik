using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed partial class CustomerServiceAiDeskService
{
    private async Task ProcessRoundAsync(
        int selectedOrCompanyNetworkId,
        int conversationId,
        string actorUserId,
        string managerMessage,
        IReadOnlyList<NetworkCustomerServiceAiAgent> agents,
        CustomerServiceDeskProcessMode mode,
        CancellationToken ct)
    {
        string modeLabel = mode switch
        {
            CustomerServiceDeskProcessMode.Sequential => "تسلسلي",
            CustomerServiceDeskProcessMode.Coordinated => "منسّق",
            _ => "متوازٍ"
        };

        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = conversationId,
            Author = CustomerServiceMessageAuthor.System,
            Body = $"جولة مكتب المدير — الوضع: {modeLabel} — المشاركون: "
                   + string.Join("، ", agents.Select(a => a.DisplayName)),
            SuggestedAction = "desk_round",
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        if (agents.Count == 1)
        {
            CustomerServiceActionResult one = await aiEmployee.HandleCustomerTurnAsync(
                selectedOrCompanyNetworkId,
                conversationId,
                managerMessage,
                actorUserId,
                sendToExternalChannel: false,
                ct,
                forcedAgentId: agents[0].Id,
                contextAddon: "أنت في مكتب المدير. خاطب المدير مباشرة وقدّم نتيجة عملية.",
                deskMode: true,
                suppressRefer: true,
                staffFacingSummary: false);
            await EnsureDeskResultVisibleAsync(conversationId, agents[0].Id, one, ct);
            return;
        }

        if (mode == CustomerServiceDeskProcessMode.Sequential)
        {
            var chain = new List<string>();
            foreach (NetworkCustomerServiceAiAgent agent in agents)
            {
                string addon = "أنت في مكتب المدير (وضع تسلسلي). التزم بترتيبك ولا تُحل لزميل.\n"
                               + "طلب المدير الأصلي:\n" + managerMessage;
                if (chain.Count > 0)
                {
                    addon += "\n\nمساهمات الزملاء السابقين:\n" + string.Join("\n---\n", chain);
                }

                CustomerServiceActionResult step = await aiEmployee.HandleCustomerTurnAsync(
                    selectedOrCompanyNetworkId,
                    conversationId,
                    managerMessage,
                    actorUserId,
                    sendToExternalChannel: false,
                    ct,
                    forcedAgentId: agent.Id,
                    contextAddon: addon,
                    deskMode: true,
                    suppressRefer: true,
                    staffFacingSummary: false);
                await EnsureDeskResultVisibleAsync(conversationId, agent.Id, step, ct);

                string? lastBody = await db.CustomerServiceMessages.AsNoTracking()
                    .Where(m => m.ConversationId == conversationId
                                && m.Author == CustomerServiceMessageAuthor.Assistant
                                && m.AiAgentId == agent.Id)
                    .OrderByDescending(m => m.Id)
                    .Select(m => m.Body)
                    .FirstOrDefaultAsync(ct);
                chain.Add($"{agent.DisplayName}: {(lastBody ?? step.Message)}");
            }

            return;
        }

        // Parallel + Coordinated contributions
        var contributions = new List<string>();
        foreach (NetworkCustomerServiceAiAgent agent in agents)
        {
            string addon = mode == CustomerServiceDeskProcessMode.Coordinated
                ? "أنت في مكتب المدير (وضع منسّق). قدّم مساهمة مختصرة من اختصاصك فقط؛ المنسّق سيلخّص لاحقاً. تجاهل ردود زملاء AI الأخرى في السجل."
                : "أنت في مكتب المدير (وضع متوازٍ). أجب على طلب المدير من اختصاصك بشكل مستقل. تجاهل ردود زملاء AI الأخرى في السجل إن وُجدت.";

            CustomerServiceActionResult step = await aiEmployee.HandleCustomerTurnAsync(
                selectedOrCompanyNetworkId,
                conversationId,
                managerMessage,
                actorUserId,
                sendToExternalChannel: false,
                ct,
                forcedAgentId: agent.Id,
                contextAddon: addon,
                deskMode: true,
                suppressRefer: true,
                staffFacingSummary: false);
            await EnsureDeskResultVisibleAsync(conversationId, agent.Id, step, ct);

            string? lastBody = await db.CustomerServiceMessages.AsNoTracking()
                .Where(m => m.ConversationId == conversationId
                            && m.Author == CustomerServiceMessageAuthor.Assistant
                            && m.AiAgentId == agent.Id)
                .OrderByDescending(m => m.Id)
                .Select(m => m.Body)
                .FirstOrDefaultAsync(ct);
            if (!string.IsNullOrWhiteSpace(lastBody))
            {
                contributions.Add(lastBody);
            }
        }

        if (mode != CustomerServiceDeskProcessMode.Coordinated)
        {
            return;
        }

        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        NetworkCustomerServiceAiAgent? copilot = await aiTeam.ResolveEnabledAgentByRoleAsync(
            companyId, CustomerServiceAiAgentRole.InternalCopilot, ct);
        if (copilot == null)
        {
            db.CustomerServiceMessages.Add(new CustomerServiceMessage
            {
                ConversationId = conversationId,
                Author = CustomerServiceMessageAuthor.System,
                Body = "تعذّر التنسيق النهائي: المساعد الداخلي غير مفعّل.",
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync(ct);
            return;
        }

        string summaryPrompt =
            "لخّص مساهمات فريق AI التالية في نتيجة واحدة واضحة ومباشرة لمدير الشركة، مع نقاط تنفيذ إن وُجدت:\n\n"
            + string.Join("\n\n---\n\n", contributions);

        await aiEmployee.HandleCustomerTurnAsync(
            selectedOrCompanyNetworkId,
            conversationId,
            summaryPrompt,
            actorUserId,
            sendToExternalChannel: false,
            ct,
            forcedAgentId: copilot.Id,
            contextAddon: "طلب المدير الأصلي:\n" + managerMessage,
            deskMode: true,
            suppressRefer: true,
            staffFacingSummary: true);
    }

    private async Task EnsureDeskResultVisibleAsync(
        int conversationId,
        int agentId,
        CustomerServiceActionResult result,
        CancellationToken ct)
    {
        if (result.Ok)
        {
            return;
        }

        bool hasAssistant = await db.CustomerServiceMessages.AsNoTracking()
            .AnyAsync(
                m => m.ConversationId == conversationId
                     && m.Author == CustomerServiceMessageAuthor.Assistant
                     && m.AiAgentId == agentId
                     && m.CreatedAtUtc >= DateTime.UtcNow.AddMinutes(-2),
                ct);
        if (hasAssistant)
        {
            return;
        }

        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = conversationId,
            Author = CustomerServiceMessageAuthor.System,
            Body = string.IsNullOrWhiteSpace(result.Message)
                ? "تعذّرت معالجة طلب مكتب المدير."
                : result.Message,
            SuggestedAction = "desk_error",
            AiAgentId = agentId,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
    }

    private async Task<List<NetworkCustomerServiceAiAgent>> ResolveParticipantsAsync(
        int companyId,
        IReadOnlyList<int> agentIds,
        CancellationToken ct)
    {
        List<int> distinct = agentIds.Where(id => id > 0).Distinct().Take(MaxParticipants).ToList();
        if (distinct.Count == 0)
        {
            return [];
        }

        Dictionary<int, NetworkCustomerServiceAiAgent> map = await db.NetworkCustomerServiceAiAgents
            .AsNoTracking()
            .Where(a => a.NetworkId == companyId
                        && distinct.Contains(a.Id)
                        && a.Role != CustomerServiceAiAgentRole.InternalCopilot)
            .ToDictionaryAsync(a => a.Id, ct);

        var ordered = new List<NetworkCustomerServiceAiAgent>();
        foreach (int id in distinct)
        {
            if (map.TryGetValue(id, out NetworkCustomerServiceAiAgent? agent))
            {
                ordered.Add(agent);
            }
        }

        return ordered;
    }

    private async Task<int> ResolveCompanyNetworkIdAsync(int selectedNetworkId, CancellationToken ct)
    {
        var selected = await db.Networks.AsNoTracking()
            .Where(n => n.Id == selectedNetworkId)
            .Select(n => new { n.Id, n.ParentNetworkId })
            .FirstOrDefaultAsync(ct);
        return selected?.ParentNetworkId ?? selected?.Id ?? selectedNetworkId;
    }

    private static string Truncate(string? value, int max)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        value = value.Trim();
        return value.Length <= max ? value : value[..(max - 1)] + "…";
    }
}
