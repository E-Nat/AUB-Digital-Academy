using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AUBDigitalAcademy.Models.Enums;

namespace AUBDigitalAcademy.Models;

public class StudentInvoice
{
    public int Id { get; set; }

    [Required]
    [StringLength(40)]
    public string InvoiceNumber { get; set; } = string.Empty;

    [Required]
    public string StudentId { get; set; } = string.Empty;

    [ForeignKey(nameof(StudentId))]
    public virtual User Student { get; set; } = null!;

    public int SemesterId { get; set; }

    [ForeignKey(nameof(SemesterId))]
    public virtual Semester Semester { get; set; } = null!;

    [Required]
    [StringLength(200)]
    public string Description { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,2)")]
    public decimal AmountDue { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal AmountPaid { get; set; }

    public DateTime DueDate { get; set; }

    public InvoiceStatus Status { get; set; } = InvoiceStatus.Issued;

    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;

    public string? CreatedById { get; set; }

    [ForeignKey(nameof(CreatedById))]
    public virtual User? CreatedBy { get; set; }

    public virtual ICollection<PaymentTransaction> Payments { get; set; } = new List<PaymentTransaction>();
}
