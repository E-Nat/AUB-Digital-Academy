using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AUBDigitalAcademy.Models;

/// <summary>
/// Represents an official final course score/transcript record (separate from individual assessment attempts).
/// Follows Phase 4/6 grading rules: raw score, percentage, and 50% Pass/Fail without letter grades, GPA, or weighted grading.
/// </summary>
public class FinalGrade
{
    public int Id { get; set; }

    [Required]
    public string StudentId { get; set; } = string.Empty;

    [ForeignKey(nameof(StudentId))]
    public virtual User Student { get; set; } = null!;

    public int CourseId { get; set; }

    [ForeignKey(nameof(CourseId))]
    public virtual Course Course { get; set; } = null!;

    public double Score { get; set; }

    public double MaxScore { get; set; } = 100.0;

    public bool IsPublished { get; set; }

    [StringLength(1000)]
    public string? Remarks { get; set; }

    public string? GradedById { get; set; }

    [ForeignKey(nameof(GradedById))]
    public virtual User? GradedBy { get; set; }

    public DateTime GradedAt { get; set; } = DateTime.UtcNow;

    public DateTime? PublishedAt { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [NotMapped]
    public double Percentage => MaxScore > 0 ? Math.Round((Score / MaxScore) * 100.0, 2) : 0.0;

    [NotMapped]
    public bool IsPassed => Percentage >= 50.0;
}
