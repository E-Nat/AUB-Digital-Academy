using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AUBDigitalAcademy.Models.Enums;

namespace AUBDigitalAcademy.Models;

public class PaymentTransaction
{
    public int Id { get; set; }

    [Required]
    [StringLength(50)]
    public string ReferenceNumber { get; set; } = string.Empty;

    [Required]
    public string StudentId { get; set; } = string.Empty;

    [ForeignKey(nameof(StudentId))]
    public virtual User Student { get; set; } = null!;

    public int? StudentInvoiceId { get; set; }

    [ForeignKey(nameof(StudentInvoiceId))]
    public virtual StudentInvoice? StudentInvoice { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.BankTransfer;

    public PaymentStatus Status { get; set; } = PaymentStatus.Completed;

    [StringLength(250)]
    public string? Notes { get; set; }

    public DateTime PaidAtUtc { get; set; } = DateTime.UtcNow;

    public string? RecordedById { get; set; }

    [ForeignKey(nameof(RecordedById))]
    public virtual User? RecordedBy { get; set; }
}
