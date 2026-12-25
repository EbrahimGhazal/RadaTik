using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace RadaTik.Models;

public enum CustomerServiceConversationStatus
{
    Open = 0,
    WaitingHuman = 1,
    Closed = 2
}

public enum CustomerServiceMessageAuthor
{
    Employee = 0,
    Assistant = 1,
    System = 2,
    Customer = 3
}

public enum CustomerServiceChannel : byte
{
    Internal = 0,
    Telegram = 1,
    WhatsApp = 2
}

/// <summary>وضع معالجة طلبات مكتب المدير مع موظفي AI.</summary>
public enum CustomerServiceDeskProcessMode : byte
{
    Parallel = 0,
    Sequential = 1,
    Coordinated = 2
}

/// <summary>محادثة خدمة عملاء (صندوق وارد + مساعد + قنوات خارجية).</summary>
public sealed class CustomerServiceConversation
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    public int? ClientId { get; set; }

    [Required]
    [StringLength(450)]
    public string CreatedByUserId { get; set; } = string.Empty;

    [StringLength(450)]
    public string? AssignedToUserId { get; set; }

    public CustomerServiceConversationStatus Status { get; set; } = CustomerServiceConversationStatus.Open;

    [StringLength(200)]
    public string? Subject { get; set; }

    [StringLength(40)]
    public string? ContactPhone { get; set; }

    public int? LinkedMaintenanceRequestId { get; set; }

    public int? LinkedSpeedChangeRequestId { get; set; }

    public CustomerServiceChannel Channel { get; set; } = CustomerServiceChannel.Internal;

    /// <summary>معرّف خارجي: chat_id تلغرام أو رقم واتساب.</summary>
    [StringLength(64)]
    public string? ExternalThreadId { get; set; }

    public bool IsProactive { get; set; }

    /// <summary>موظف AI النشط على المحادثة (إن وُجد فريق أدوار).</summary>
    public int? ActiveAiAgentId { get; set; }

    public CustomerServiceIntentCategory? IntentCategory { get; set; }

    public CustomerServicePriority Priority { get; set; } = CustomerServicePriority.Normal;

    /// <summary>ملخص جاهز للموظف عند التحويل من AI.</summary>
    [StringLength(2000)]
    public string? HandoffSummary { get; set; }

    /// <summary>ملخص إحالة بين موظفي AI (يبقى حتى refer جديد أو handoff بشري أو إغلاق).</summary>
    [StringLength(2000)]
    public string? AiReferralSummary { get; set; }

    /// <summary>وكيل AI المُحال إليه — يُفضَّل على توجيه النيّة ما دام مفعّلاً.</summary>
    public int? ReferredToAiAgentId { get; set; }

    /// <summary>محادثة مكتب المدير مع موظفي AI (معزولة عن صندوق العملاء).</summary>
    public bool IsManagerDesk { get; set; }

    public CustomerServiceDeskProcessMode DeskProcessMode { get; set; } = CustomerServiceDeskProcessMode.Parallel;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ClosedAtUtc { get; set; }

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }

    [ForeignKey(nameof(ClientId))]
    [ValidateNever]
    public Client? Client { get; set; }

    [ForeignKey(nameof(CreatedByUserId))]
    [ValidateNever]
    public ApplicationUser? CreatedByUser { get; set; }

    [ForeignKey(nameof(AssignedToUserId))]
    [ValidateNever]
    public ApplicationUser? AssignedToUser { get; set; }

    [ForeignKey(nameof(LinkedMaintenanceRequestId))]
    [ValidateNever]
    public MaintenanceRequest? LinkedMaintenanceRequest { get; set; }

    [ForeignKey(nameof(LinkedSpeedChangeRequestId))]
    [ValidateNever]
    public SpeedChangeRequest? LinkedSpeedChangeRequest { get; set; }

    [ForeignKey(nameof(ActiveAiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? ActiveAiAgent { get; set; }

    [ForeignKey(nameof(ReferredToAiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? ReferredToAiAgent { get; set; }

    [ValidateNever]
    public ICollection<CustomerServiceMessage> Messages { get; set; } = new List<CustomerServiceMessage>();

    [ValidateNever]
    public ICollection<CustomerServiceDeskParticipant> DeskParticipants { get; set; } = new List<CustomerServiceDeskParticipant>();
}

/// <summary>مشاركو مكتب المدير في محادثة داخلية.</summary>
public sealed class CustomerServiceDeskParticipant
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int ConversationId { get; set; }

    public int AiAgentId { get; set; }

    public int SortOrder { get; set; }

    [ForeignKey(nameof(ConversationId))]
    [ValidateNever]
    public CustomerServiceConversation? Conversation { get; set; }

    [ForeignKey(nameof(AiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? AiAgent { get; set; }
}

public sealed class CustomerServiceMessage
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int ConversationId { get; set; }

    public CustomerServiceMessageAuthor Author { get; set; }

    [StringLength(450)]
    public string? AuthorUserId { get; set; }

    [Required]
    [StringLength(4000)]
    public string Body { get; set; } = string.Empty;

    /// <summary>إجراء مقترح من المساعد: create_ticket | handoff | none | draft</summary>
    [StringLength(40)]
    public string? SuggestedAction { get; set; }

    public int? AiAgentId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(ConversationId))]
    [ValidateNever]
    public CustomerServiceConversation? Conversation { get; set; }

    [ForeignKey(nameof(AuthorUserId))]
    [ValidateNever]
    public ApplicationUser? AuthorUser { get; set; }

    [ForeignKey(nameof(AiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? AiAgent { get; set; }
}
