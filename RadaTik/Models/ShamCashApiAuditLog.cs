using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

/// <summary>سجل طلبات/استجابات شام كاش API للاحتفاظ ≥ 5 سنوات.</summary>
public class ShamCashApiAuditLog
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    [Required]
    [StringLength(40)]
    public string Direction { get; set; } = "Request";

    [Required]
    [StringLength(80)]
    public string Endpoint { get; set; } = string.Empty;

    [StringLength(120)]
    public string? BillNo { get; set; }

    public int? ClientPaymentIntentId { get; set; }

    public int? HttpStatus { get; set; }

    public int? ResultCode { get; set; }

    /// <summary>ملخص آمن بدون secretKey.</summary>
    public string? PayloadSummary { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
