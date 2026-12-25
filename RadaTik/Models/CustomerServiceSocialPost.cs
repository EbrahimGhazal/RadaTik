using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace RadaTik.Models;

public enum SocialPostPlatform : byte
{
    [Display(Name = "عام")]
    General = 0,

    [Display(Name = "فيسبوك")]
    Facebook = 1,

    [Display(Name = "إنستغرام")]
    Instagram = 2,

    [Display(Name = "تيك توك")]
    TikTok = 3,

    [Display(Name = "واتساب")]
    WhatsApp = 4
}

public enum SocialPostFormat : byte
{
    [Display(Name = "مربع 1080")]
    Square1080 = 0,

    [Display(Name = "ستوري / حالة واتساب")]
    StoryReel = 1,

    [Display(Name = "OG 1200×630")]
    Og = 2
}

public enum SocialPostTheme : byte
{
    [Display(Name = "فاتح")]
    Light = 0,

    [Display(Name = "داكن")]
    Dark = 1
}

/// <summary>غرض المسودة البصرية — يوجّه النص وتركيبة الصورة.</summary>
public enum SocialPostKind : byte
{
    [Display(Name = "عام")]
    General = 0,

    [Display(Name = "موعد التسديد")]
    PaymentDue = 1,

    [Display(Name = "تهنئة / مناسبة")]
    Greeting = 2,

    [Display(Name = "عرض / تخفيض")]
    Offer = 3
}

public enum SocialPostStatus : byte
{
    [Display(Name = "مسودة")]
    Draft = 0,

    [Display(Name = "جاهز")]
    Ready = 1,

    [Display(Name = "نُشر يدوياً")]
    PublishedManual = 2,

    [Display(Name = "ملغى")]
    Discarded = 3
}

/// <summary>مسودة منشور سوشال ميديا (نص + صورة مركّبة) جاهزة للمراجعة والنشر اليدوي.</summary>
public sealed class CustomerServiceSocialPost
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    public int? CreatedByAiAgentId { get; set; }

    public int? ConversationId { get; set; }

    public SocialPostPlatform Platform { get; set; } = SocialPostPlatform.General;

    public SocialPostFormat Format { get; set; } = SocialPostFormat.Square1080;

    public SocialPostTheme Theme { get; set; } = SocialPostTheme.Light;

    [Required]
    [StringLength(500)]
    public string HeadlineOnImage { get; set; } = string.Empty;

    [Required]
    [StringLength(2000)]
    public string Caption { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Hashtags { get; set; }

    [Required]
    [StringLength(500)]
    public string ImageRelativePath { get; set; } = string.Empty;

    public SocialPostStatus Status { get; set; } = SocialPostStatus.Draft;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ReadyAtUtc { get; set; }

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }

    [ForeignKey(nameof(CreatedByAiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? CreatedByAiAgent { get; set; }

    [ForeignKey(nameof(ConversationId))]
    [ValidateNever]
    public CustomerServiceConversation? Conversation { get; set; }
}
