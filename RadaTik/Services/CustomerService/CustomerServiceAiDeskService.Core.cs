using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed partial class CustomerServiceAiDeskService(
    ApplicationDbContext db,
    ICustomerServiceAiTeamService aiTeam,
    ICustomerServiceAiEmployeeService aiEmployee,
    ILogger<CustomerServiceAiDeskService> logger) : ICustomerServiceAiDeskService
{
    private const int MaxParticipants = 5;

    public async Task<IReadOnlyList<CustomerServiceAiDeskThreadListItem>> ListThreadsAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            db, selectedOrCompanyNetworkId, ct);

        List<CustomerServiceConversation> rows = await db.CustomerServiceConversations
            .AsNoTracking()
            .Where(c => scope.Contains(c.NetworkId) && c.IsManagerDesk)
            .OrderByDescending(c => c.UpdatedAtUtc)
            .Take(50)
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return [];
        }

        List<int> ids = rows.Select(r => r.Id).ToList();
        var participants = await db.CustomerServiceDeskParticipants.AsNoTracking()
            .Where(p => ids.Contains(p.ConversationId))
            .Include(p => p.AiAgent)
            .OrderBy(p => p.SortOrder)
            .ToListAsync(ct);
        Dictionary<int, List<string>> namesByConv = participants
            .GroupBy(p => p.ConversationId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(p => p.AiAgent?.DisplayName ?? ("#" + p.AiAgentId)).ToList());

        List<CustomerServiceMessage> recent = await db.CustomerServiceMessages.AsNoTracking()
            .Where(m => ids.Contains(m.ConversationId))
            .OrderByDescending(m => m.CreatedAtUtc)
            .ToListAsync(ct);
        Dictionary<int, string> lastBodies = [];
        foreach (CustomerServiceMessage msg in recent)
        {
            lastBodies.TryAdd(msg.ConversationId, msg.Body);
        }

        return rows.Select(r => new CustomerServiceAiDeskThreadListItem
        {
            Id = r.Id,
            Subject = r.Subject,
            Mode = r.DeskProcessMode,
            UpdatedAtUtc = r.UpdatedAtUtc,
            LastPreview = Truncate(lastBodies.GetValueOrDefault(r.Id), 120),
            ParticipantNames = namesByConv.GetValueOrDefault(r.Id) ?? []
        }).ToList();
    }

    public async Task<CustomerServiceAiDeskThreadDetail?> GetThreadAsync(
        int selectedOrCompanyNetworkId,
        int conversationId,
        CancellationToken ct = default)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            db, selectedOrCompanyNetworkId, ct);
        CustomerServiceConversation? conv = await db.CustomerServiceConversations.AsNoTracking()
            .FirstOrDefaultAsync(
                c => c.Id == conversationId && scope.Contains(c.NetworkId) && c.IsManagerDesk,
                ct);
        if (conv == null)
        {
            return null;
        }

        List<CustomerServiceDeskParticipant> parts = await db.CustomerServiceDeskParticipants.AsNoTracking()
            .Where(p => p.ConversationId == conversationId)
            .Include(p => p.AiAgent)
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);

        List<CustomerServiceMessage> messages = await db.CustomerServiceMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .Include(m => m.AiAgent)
            .OrderBy(m => m.CreatedAtUtc)
            .ThenBy(m => m.Id)
            .ToListAsync(ct);

        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        List<CustomerServiceSocialPost> posts = await db.CustomerServiceSocialPosts.AsNoTracking()
            .Where(p => p.NetworkId == companyId && p.ConversationId == conversationId)
            .OrderByDescending(p => p.Id)
            .Take(20)
            .ToListAsync(ct);

        List<CustomerServiceAiTechnicalReport> techReports = await db.CustomerServiceAiTechnicalReports.AsNoTracking()
            .Where(r => r.NetworkId == companyId && r.ConversationId == conversationId)
            .OrderByDescending(r => r.Id)
            .Take(20)
            .ToListAsync(ct);

        List<CustomerServiceAiStudyReport> studyReports = await db.CustomerServiceAiStudyReports.AsNoTracking()
            .Where(r => r.NetworkId == companyId && r.ConversationId == conversationId)
            .OrderByDescending(r => r.Id)
            .Take(20)
            .ToListAsync(ct);

        List<CustomerServiceMikroTikScriptDraft> mtScripts = await db.CustomerServiceMikroTikScriptDrafts.AsNoTracking()
            .Where(d => d.NetworkId == companyId && d.ConversationId == conversationId)
            .OrderByDescending(d => d.Id)
            .Take(20)
            .ToListAsync(ct);

        var artifacts = new List<CustomerServiceAiDeskArtifact>();
        foreach (CustomerServiceSocialPost post in posts)
        {
            artifacts.Add(new CustomerServiceAiDeskArtifact
            {
                Kind = "social_post",
                Id = post.Id,
                Label = $"مسودة منشور #{post.Id}"
            });
        }

        foreach (CustomerServiceAiTechnicalReport report in techReports)
        {
            artifacts.Add(new CustomerServiceAiDeskArtifact
            {
                Kind = "technical_report",
                Id = report.Id,
                Label = $"تقرير تقني #{report.Id}"
            });
        }

        foreach (CustomerServiceAiStudyReport report in studyReports)
        {
            artifacts.Add(new CustomerServiceAiDeskArtifact
            {
                Kind = "study_report",
                Id = report.Id,
                Label = $"تقرير دراسات #{report.Id}"
            });
        }

        foreach (CustomerServiceMikroTikScriptDraft draft in mtScripts)
        {
            artifacts.Add(new CustomerServiceAiDeskArtifact
            {
                Kind = "mikrotik_script",
                Id = draft.Id,
                Label = $"سكربت MikroTik #{draft.Id}"
            });
        }

        if (conv.LinkedMaintenanceRequestId.HasValue)
        {
            artifacts.Add(new CustomerServiceAiDeskArtifact
            {
                Kind = "ticket",
                Id = conv.LinkedMaintenanceRequestId.Value,
                Label = $"تذكرة صيانة #{conv.LinkedMaintenanceRequestId}"
            });
        }

        return new CustomerServiceAiDeskThreadDetail
        {
            Id = conv.Id,
            Subject = conv.Subject,
            Mode = conv.DeskProcessMode,
            Status = conv.Status,
            CreatedAtUtc = conv.CreatedAtUtc,
            UpdatedAtUtc = conv.UpdatedAtUtc,
            Participants = parts.Select(p => new CustomerServiceAiDeskParticipantInfo
            {
                AiAgentId = p.AiAgentId,
                DisplayName = p.AiAgent?.DisplayName ?? ("#" + p.AiAgentId),
                Role = p.AiAgent?.Role ?? CustomerServiceAiAgentRole.Reception,
                SortOrder = p.SortOrder,
                IsEnabled = p.AiAgent?.IsEnabled ?? false
            }).ToList(),
            Messages = messages.Select(m => new CustomerServiceAiDeskMessageItem
            {
                Id = m.Id,
                Author = m.Author,
                Body = m.Body,
                SuggestedAction = m.SuggestedAction,
                AiAgentId = m.AiAgentId,
                AiAgentName = m.AiAgent?.DisplayName,
                CreatedAtUtc = m.CreatedAtUtc
            }).ToList(),
            Artifacts = artifacts
        };
    }

    public async Task<CustomerServiceActionResult> StartThreadAsync(
        int selectedOrCompanyNetworkId,
        string actorUserId,
        IReadOnlyList<int> agentIds,
        CustomerServiceDeskProcessMode mode,
        string? subject,
        string firstMessage,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(firstMessage))
        {
            return new CustomerServiceActionResult { Ok = false, Message = "اكتب الطلب أولاً." };
        }

        await aiTeam.EnsureSeededAsync(selectedOrCompanyNetworkId, ct);
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        List<NetworkCustomerServiceAiAgent> agents = await ResolveParticipantsAsync(companyId, agentIds, ct);
        if (agents.Count == 0)
        {
            return new CustomerServiceActionResult { Ok = false, Message = "اختر موظفاً واحداً على الأقل." };
        }

        var conv = new CustomerServiceConversation
        {
            NetworkId = companyId,
            CreatedByUserId = actorUserId,
            Status = CustomerServiceConversationStatus.Open,
            Channel = CustomerServiceChannel.Internal,
            IsManagerDesk = true,
            DeskProcessMode = mode,
            Subject = string.IsNullOrWhiteSpace(subject)
                ? Truncate(firstMessage.Trim(), 80)
                : Truncate(subject.Trim(), 200),
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        db.CustomerServiceConversations.Add(conv);
        await db.SaveChangesAsync(ct);

        for (int i = 0; i < agents.Count; i++)
        {
            db.CustomerServiceDeskParticipants.Add(new CustomerServiceDeskParticipant
            {
                ConversationId = conv.Id,
                AiAgentId = agents[i].Id,
                SortOrder = i
            });
        }

        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = conv.Id,
            Author = CustomerServiceMessageAuthor.Employee,
            AuthorUserId = actorUserId,
            Body = firstMessage.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        try
        {
            await ProcessRoundAsync(selectedOrCompanyNetworkId, conv.Id, actorUserId, firstMessage.Trim(), agents, mode, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "desk start process failed for conversation {Id}", conv.Id);
            db.CustomerServiceMessages.Add(new CustomerServiceMessage
            {
                ConversationId = conv.Id,
                Author = CustomerServiceMessageAuthor.System,
                Body = "تعذّرت معالجة الجولة: " + Truncate(ex.Message, 500),
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync(ct);
        }

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم إنشاء محادثة المكتب ومعالجة الطلب.",
            ConversationId = conv.Id
        };
    }

    public async Task<CustomerServiceActionResult> SendAsync(
        int selectedOrCompanyNetworkId,
        int conversationId,
        string actorUserId,
        string body,
        IReadOnlyList<int>? agentIds,
        CustomerServiceDeskProcessMode? mode,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return new CustomerServiceActionResult { Ok = false, Message = "رسالة فارغة" };
        }

        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            db, selectedOrCompanyNetworkId, ct);
        CustomerServiceConversation? conv = await db.CustomerServiceConversations
            .FirstOrDefaultAsync(
                c => c.Id == conversationId && scope.Contains(c.NetworkId) && c.IsManagerDesk,
                ct);
        if (conv == null)
        {
            return new CustomerServiceActionResult { Ok = false, Message = "المحادثة غير موجودة" };
        }

        if (conv.Status == CustomerServiceConversationStatus.Closed)
        {
            return new CustomerServiceActionResult { Ok = false, Message = "المحادثة مغلقة" };
        }

        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        if (mode.HasValue)
        {
            conv.DeskProcessMode = mode.Value;
        }

        List<NetworkCustomerServiceAiAgent> agents;
        if (agentIds is { Count: > 0 })
        {
            agents = await ResolveParticipantsAsync(companyId, agentIds, ct);
            if (agents.Count == 0)
            {
                return new CustomerServiceActionResult { Ok = false, Message = "اختر موظفاً واحداً على الأقل." };
            }

            List<CustomerServiceDeskParticipant> existing = await db.CustomerServiceDeskParticipants
                .Where(p => p.ConversationId == conversationId)
                .ToListAsync(ct);
            db.CustomerServiceDeskParticipants.RemoveRange(existing);
            for (int i = 0; i < agents.Count; i++)
            {
                db.CustomerServiceDeskParticipants.Add(new CustomerServiceDeskParticipant
                {
                    ConversationId = conversationId,
                    AiAgentId = agents[i].Id,
                    SortOrder = i
                });
            }
        }
        else
        {
            List<int> storedIds = await db.CustomerServiceDeskParticipants
                .Where(p => p.ConversationId == conversationId)
                .OrderBy(p => p.SortOrder)
                .Select(p => p.AiAgentId)
                .ToListAsync(ct);
            agents = await ResolveParticipantsAsync(companyId, storedIds, ct);
            if (agents.Count == 0)
            {
                return new CustomerServiceActionResult { Ok = false, Message = "لا مشاركين في هذه المحادثة." };
            }
        }

        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = conversationId,
            Author = CustomerServiceMessageAuthor.Employee,
            AuthorUserId = actorUserId,
            Body = body.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        });
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        try
        {
            await ProcessRoundAsync(
                selectedOrCompanyNetworkId,
                conversationId,
                actorUserId,
                body.Trim(),
                agents,
                conv.DeskProcessMode,
                ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "desk send process failed for conversation {Id}", conversationId);
            db.CustomerServiceMessages.Add(new CustomerServiceMessage
            {
                ConversationId = conversationId,
                Author = CustomerServiceMessageAuthor.System,
                Body = "تعذّرت معالجة الجولة: " + Truncate(ex.Message, 500),
                CreatedAtUtc = DateTime.UtcNow
            });
            conv.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم الإرسال ومعالجة الطلب.",
            ConversationId = conversationId
        };
    }

}
