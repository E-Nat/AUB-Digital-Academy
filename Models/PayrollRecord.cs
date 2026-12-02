using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AUBDigitalAcademy.Models.Enums;

namespace AUBDigitalAcademy.Models;

public class PayrollRecord
{
    public int Id { get; set; }

    [Required]
    public string StaffUserId { get; set; } = string.Empty;

    [ForeignKey(nameof(StaffUserId))]
    public virtual User StaffUser { get; set; } = null!;

    [Required]
    [StringLength(30)]
    public string RoleLabel { get; set; } = "Teacher";

    public int PeriodYear { get; set; }

    public int PeriodMonth { get; set; }

    public int CoursesAssignedCount { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal BaseSalary { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal TeachingAllowance { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Deductions { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal NetPay { get; set; }

    public PayrollStatus Status { get; set; } = PayrollStatus.Pending;

    [StringLength(60)]
    public string? ReferenceNumber { get; set; }

    [StringLength(250)]
    public string? Notes { get; set; }

    public DateTime? PaidAtUtc { get; set; }

    public string? ProcessedById { get; set; }

    [ForeignKey(nameof(ProcessedById))]
    public virtual User? ProcessedBy { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
