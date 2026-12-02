using System.ComponentModel.DataAnnotations;
using AUBDigitalAcademy.Models.Enums;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace AUBDigitalAcademy.Models.ViewModels;

public sealed record AdminOperationResult(bool Success, string Message, int? EntityId = null);

// =========================================================================
// 1. REPORTS & ANALYTICS
// =========================================================================

public class AdminCourseReportRowViewModel
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string MajorName { get; set; } = string.Empty;
    public string SemesterName { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public CourseStatus Status { get; set; }
    public int EnrolledCount { get; set; }
    public int VideoLessonsCount { get; set; }
    public int CompletedVideoRecordsCount { get; set; }
    public int QuizSubmissionsCount { get; set; }
    public int PassedQuizCount { get; set; }
    public int GradedAssignmentsCount { get; set; }
    public int PassedAssignmentsCount { get; set; }

    public int QuizPassRate => QuizSubmissionsCount > 0
        ? (int)Math.Round((double)PassedQuizCount / QuizSubmissionsCount * 100)
        : 0;

    public int AssignmentPassRate => GradedAssignmentsCount > 0
        ? (int)Math.Round((double)PassedAssignmentsCount / GradedAssignmentsCount * 100)
        : 0;
}

public class AdminMajorEnrollmentSummaryViewModel
{
    public string MajorName { get; set; } = string.Empty;
    public int CoursesCount { get; set; }
    public int EnrollmentsCount { get; set; }
}

public class AdminReportsViewModel
{
    public int? SelectedSemesterId { get; set; }
    public int? SelectedMajorId { get; set; }
    public List<SelectListItem> SemesterOptions { get; set; } = new();
    public List<SelectListItem> MajorOptions { get; set; } = new();

    public int TotalCourses { get; set; }
    public int TotalEnrollments { get; set; }
    public int TotalQuizSubmissions { get; set; }
    public int OverallQuizPassRate { get; set; }
    public int TotalGradedAssignments { get; set; }
    public int OverallAssignmentPassRate { get; set; }
    public int CompletedVideoProgressRecords { get; set; }
    public int LoginsLast7Days { get; set; }

    public List<AdminMajorEnrollmentSummaryViewModel> MajorBreakdown { get; set; } = new();
    public List<AdminCourseReportRowViewModel> CourseReports { get; set; } = new();
}

// =========================================================================
// 2. SYSTEM SETTINGS & LOOKUPS
// =========================================================================

public class SystemLookupItemViewModel
{
    public int Id { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; }
}

public class AdminSettingsViewModel
{
    [Required]
    [StringLength(150)]
    public string InstitutionName { get; set; } = "AUB Digital Academy";

    [Required]
    [EmailAddress]
    [StringLength(150)]
    public string SupportEmail { get; set; } = "support@aub.edu";

    [Range(1, 20)]
    public int DefaultQuizMaxAttempts { get; set; } = 3;

    [Range(1, 100)]
    public int DefaultPassThresholdPercent { get; set; } = 50;

    public bool AllowStudentSelfRegistration { get; set; } = true;

    [StringLength(300)]
    public string? MaintenanceBannerText { get; set; }

    // Live platform diagnostics (read-only, never exposes secrets)
    public bool IsTelegramBotConfigured { get; set; }
    public bool IsGoogleOAuthConfigured { get; set; }
    public string CurrentSemesterName { get; set; } = "None Active";
    public DateTime? LastUpdatedAtUtc { get; set; }

    public List<SystemLookupItemViewModel> Lookups { get; set; } = new();
}

// =========================================================================
// 3. ACADEMIC SCHEDULE
// =========================================================================

public class AdminScheduleItemViewModel
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public string SemesterName { get; set; } = string.Empty;
    public ScheduleSessionType SessionType { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public string RoomOrLink { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public DateTime? SpecificDate { get; set; }
    public bool IsActive { get; set; }
}

public class CreateScheduleInputModel
{
    [Required]
    public int CourseId { get; set; }

    public ScheduleSessionType SessionType { get; set; } = ScheduleSessionType.Lecture;

    public DayOfWeek DayOfWeek { get; set; } = DayOfWeek.Monday;

    [Required]
    public TimeSpan StartTime { get; set; } = new(8, 0, 0);

    [Required]
    public TimeSpan EndTime { get; set; } = new(9, 30, 0);

    [Required]
    [StringLength(120)]
    public string RoomOrLink { get; set; } = string.Empty;

    [StringLength(250)]
    public string? Notes { get; set; }

    public DateTime? SpecificDate { get; set; }
}

public class AdminScheduleViewModel
{
    public int? SelectedSemesterId { get; set; }
    public DayOfWeek? SelectedDayOfWeek { get; set; }
    public ScheduleSessionType? SelectedSessionType { get; set; }

    public List<SelectListItem> SemesterOptions { get; set; } = new();
    public List<SelectListItem> CourseOptions { get; set; } = new();
    public List<AdminScheduleItemViewModel> Sessions { get; set; } = new();
}

// =========================================================================
// 4. BILLING & INVOICES
// =========================================================================

public class AdminInvoiceItemViewModel
{
    public int Id { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string StudentId { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string? StudentUniversityId { get; set; }
    public string? StudentEmail { get; set; }
    public int SemesterId { get; set; }
    public string SemesterName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal AmountDue { get; set; }
    public decimal AmountPaid { get; set; }
    public decimal BalanceRemaining => Math.Max(0m, AmountDue - AmountPaid);
    public DateTime DueDate { get; set; }
    public InvoiceStatus Status { get; set; }
    public DateTime IssuedAtUtc { get; set; }
}

public class CreateInvoiceInputModel
{
    [Required]
    public string StudentId { get; set; } = string.Empty;

    [Required]
    public int SemesterId { get; set; }

    [Required]
    [StringLength(200)]
    public string Description { get; set; } = string.Empty;

    [Range(0.01, 1000000)]
    public decimal AmountDue { get; set; }

    [Required]
    public DateTime DueDate { get; set; } = DateTime.UtcNow.Date.AddDays(30);
}

public class AdminInvoicesViewModel
{
    public string? Search { get; set; }
    public InvoiceStatus? SelectedStatus { get; set; }
    public int? SelectedSemesterId { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int FilteredTotalCount { get; set; }

    public decimal TotalBilledAmount { get; set; }
    public decimal TotalCollectedAmount { get; set; }
    public decimal OutstandingBalance => Math.Max(0m, TotalBilledAmount - TotalCollectedAmount);
    public int OpenInvoicesCount { get; set; }

    public List<SelectListItem> SemesterOptions { get; set; } = new();
    public List<SelectListItem> StudentOptions { get; set; } = new();
    public List<AdminInvoiceItemViewModel> Items { get; set; } = new();
}

// =========================================================================
// 5. FEE PAYMENTS
// =========================================================================

public class AdminPaymentItemViewModel
{
    public int Id { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public string StudentId { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string? StudentUniversityId { get; set; }
    public int? StudentInvoiceId { get; set; }
    public string? InvoiceNumber { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentStatus Status { get; set; }
    public string? Notes { get; set; }
    public DateTime PaidAtUtc { get; set; }
    public string? RecordedByName { get; set; }
}

public class RecordPaymentInputModel
{
    [Required]
    public string StudentId { get; set; } = string.Empty;

    public int? StudentInvoiceId { get; set; }

    [Range(0.01, 1000000)]
    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.BankTransfer;

    public PaymentStatus Status { get; set; } = PaymentStatus.Completed;

    [StringLength(250)]
    public string? Notes { get; set; }
}

public class AdminPaymentsViewModel
{
    public string? Search { get; set; }
    public PaymentStatus? SelectedStatus { get; set; }
    public PaymentMethod? SelectedMethod { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int FilteredTotalCount { get; set; }

    public decimal TotalCompletedAmount { get; set; }
    public decimal TotalPendingAmount { get; set; }
    public decimal TotalRefundedAmount { get; set; }
    public int CompletedTransactionsCount { get; set; }

    public List<SelectListItem> StudentOptions { get; set; } = new();
    public List<SelectListItem> OpenInvoiceOptions { get; set; } = new();
    public List<AdminPaymentItemViewModel> Items { get; set; } = new();
}

public sealed class StudentOpenInvoiceSummaryViewModel
{
    public int Id { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string SemesterName { get; set; } = string.Empty;
    public decimal BalanceRemaining { get; set; }
}

public sealed class StudentSearchResultViewModel
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? UniversityId { get; set; }
    public string? Email { get; set; }
    public string DisplayLabel { get; set; } = string.Empty;
    public List<StudentOpenInvoiceSummaryViewModel> OpenInvoices { get; set; } = new();
}

// =========================================================================
// 6. TEACHER & TA PAYROLL
// =========================================================================

public class AdminPayrollItemViewModel
{
    public int Id { get; set; }
    public string StaffUserId { get; set; } = string.Empty;
    public string StaffName { get; set; } = string.Empty;
    public string? StaffEmail { get; set; }
    public string? StaffUniversityId { get; set; }
    public string RoleLabel { get; set; } = string.Empty;
    public int PeriodYear { get; set; }
    public int PeriodMonth { get; set; }
    public int CoursesAssignedCount { get; set; }
    public decimal BaseSalary { get; set; }
    public decimal TeachingAllowance { get; set; }
    public decimal Deductions { get; set; }
    public decimal NetPay { get; set; }
    public PayrollStatus Status { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? Notes { get; set; }
    public DateTime? PaidAtUtc { get; set; }
}

public class CreatePayrollInputModel
{
    [Required]
    public string StaffUserId { get; set; } = string.Empty;

    [Range(2020, 2100)]
    public int PeriodYear { get; set; } = DateTime.UtcNow.Year;

    [Range(1, 12)]
    public int PeriodMonth { get; set; } = DateTime.UtcNow.Month;

    [Range(0, 1000000)]
    public decimal BaseSalary { get; set; }

    [Range(0, 1000000)]
    public decimal TeachingAllowance { get; set; }

    [Range(0, 1000000)]
    public decimal Deductions { get; set; }

    [StringLength(250)]
    public string? Notes { get; set; }
}

public class AdminPayrollViewModel
{
    public int PeriodYear { get; set; } = DateTime.UtcNow.Year;
    public int? PeriodMonth { get; set; }
    public PayrollStatus? SelectedStatus { get; set; }
    public string? Search { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int FilteredTotalCount { get; set; }

    public decimal TotalNetPayroll { get; set; }
    public decimal TotalPaidPayroll { get; set; }
    public int PendingRecordsCount { get; set; }
    public int PaidRecordsCount { get; set; }

    public List<SelectListItem> StaffOptions { get; set; } = new();
    public List<AdminPayrollItemViewModel> Items { get; set; } = new();
}
