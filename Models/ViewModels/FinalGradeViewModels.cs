using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace AUBDigitalAcademy.Models.ViewModels;

public record FinalGradeOperationResult(bool Success, string Message);

public class CourseFinalGradesViewModel
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string SemesterName { get; set; } = string.Empty;
    public string MajorName { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public bool CanGrade { get; set; }
    public bool IsAdmin { get; set; }

    public List<SelectListItem> AvailableCourses { get; set; } = new();
    public List<CourseFinalGradeRowViewModel> Students { get; set; } = new();

    public int EnrolledCount => Students.Count;
    public int SavedGradesCount => Students.Count(s => s.HasFinalGrade);
    public int PublishedCount => Students.Count(s => s.IsPublished);
    public int PassedCount => Students.Count(s => s.HasFinalGrade && s.IsPassed);
}

public class CourseFinalGradeRowViewModel
{
    public int? FinalGradeId { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string StudentEmail { get; set; } = string.Empty;
    public string? UniversityId { get; set; }

    // Reference metrics (unweighted assessment average & video completion)
    public int CompletedAssessmentsCount { get; set; }
    public int TotalAssessmentsCount { get; set; }
    public double? SuggestedAveragePercentage { get; set; }
    public int VideoProgressPercentage { get; set; }

    // Stored final grade fields
    public bool HasFinalGrade => FinalGradeId.HasValue;
    public double? Score { get; set; }
    public double MaxScore { get; set; } = 100.0;
    public double? Percentage => HasFinalGrade && Score.HasValue && MaxScore > 0
        ? Math.Round((Score.Value / MaxScore) * 100.0, 2)
        : null;
    public bool IsPassed => Percentage.HasValue && Percentage.Value >= 50.0;
    public bool IsPublished { get; set; }
    public string? Remarks { get; set; }
    public string? GradedByName { get; set; }
    public DateTime? GradedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
}

public class SaveFinalGradeInputModel
{
    [Required]
    public int CourseId { get; set; }

    [Required]
    public string StudentId { get; set; } = string.Empty;

    [Range(0, 10000, ErrorMessage = "Score must be non-negative.")]
    public double Score { get; set; }

    [Range(1, 10000, ErrorMessage = "Max Score must be greater than 0.")]
    public double MaxScore { get; set; } = 100.0;

    [StringLength(1000, ErrorMessage = "Remarks cannot exceed 1000 characters.")]
    public string? Remarks { get; set; }

    public bool IsPublished { get; set; }
}

public class AdminFinalGradesViewModel
{
    public int? SelectedSemesterId { get; set; }
    public int? SelectedMajorId { get; set; }
    public int? SelectedCourseId { get; set; }
    public string? Search { get; set; }
    public bool? SelectedPublished { get; set; }

    public List<SelectListItem> SemesterOptions { get; set; } = new();
    public List<SelectListItem> MajorOptions { get; set; } = new();
    public List<SelectListItem> CourseOptions { get; set; } = new();

    public int TotalRecords { get; set; }
    public int PublishedRecords { get; set; }
    public int PassedRecords { get; set; }
    public double AveragePercentage { get; set; }

    public List<AdminFinalGradeRowViewModel> Records { get; set; } = new();
    public PaginationViewModel Pagination { get; set; } = new();
}

public class AdminFinalGradeRowViewModel
{
    public int FinalGradeId { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string? UniversityId { get; set; }
    public string StudentEmail { get; set; } = string.Empty;

    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string SemesterName { get; set; } = string.Empty;
    public string MajorName { get; set; } = string.Empty;

    public double Score { get; set; }
    public double MaxScore { get; set; }
    public double Percentage { get; set; }
    public bool IsPassed { get; set; }
    public bool IsPublished { get; set; }
    public string? Remarks { get; set; }
    public string? GradedByName { get; set; }
    public DateTime GradedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
}

public class StudentTranscriptViewModel
{
    public string StudentId { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string? UniversityId { get; set; }
    public string StudentEmail { get; set; } = string.Empty;
    public DateTime? DateOfBirth { get; set; }
    public int? YearOfStudy { get; set; }
    public string? PrimaryMajor { get; set; }
    public bool IsAdminView { get; set; }
    public bool AutoPrint { get; set; }
    public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;

    public string TranscriptReferenceCode =>
        $"AUB-TR-{(string.IsNullOrWhiteSpace(UniversityId) ? StudentId[..Math.Min(6, StudentId.Length)].ToUpperInvariant() : UniversityId.ToUpperInvariant())}-{GeneratedAtUtc:yyyyMMdd}";

    public string HonorTitle
    {
        get
        {
            if (Records.Count == 0) return "Official Academic Record";
            if (PassedCoursesCount == Records.Count && OverallAveragePercentage >= 85.0) return "Honor Medal Distinction";
            if (PassedCoursesCount == Records.Count) return "Good Academic Standing";
            return "Official Academic Record";
        }
    }

    public int EnrolledCoursesCount { get; set; }
    public int ReleasedGradesCount => Records.Count;
    public int PendingReleaseCount { get; set; }
    public int PassedCoursesCount => Records.Count(r => r.IsPassed);
    public double OverallAveragePercentage => Records.Any()
        ? Math.Round(Records.Average(r => r.Percentage), 2)
        : 0.0;

    public List<StudentTranscriptRowViewModel> Records { get; set; } = new();
}

public class StudentTranscriptRowViewModel
{
    public int FinalGradeId { get; set; }
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string SemesterName { get; set; } = string.Empty;
    public string MajorName { get; set; } = string.Empty;
    public string InstructorName { get; set; } = string.Empty;

    public double Score { get; set; }
    public double MaxScore { get; set; }
    public double Percentage { get; set; }
    public bool IsPassed { get; set; }
    public string? Remarks { get; set; }
    public string? GradedByName { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime GradedAt { get; set; }
}
