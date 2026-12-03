using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Controllers;

[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly IAdminService? _adminService;
    private readonly IAdminOperationsService? _operationsService;
    private readonly UserManager<User>? _userManager;
    private readonly IAssignmentStorageService? _storageService;
    private readonly IFinalGradeService? _finalGradeService;
    private readonly IPdfReportService? _pdfReportService;

    public AdminController()
    {
    }

    public AdminController(
        ApplicationDbContext context,
        UserManager<User> userManager,
        IAssignmentStorageService storageService)
    {
        _adminService = new AUBDigitalAcademy.Services.Implementations.AdminService(context);
        _operationsService = new AUBDigitalAcademy.Services.Implementations.AdminOperationsService(context);
        _finalGradeService = new AUBDigitalAcademy.Services.Implementations.FinalGradeService(
            context,
            new LoggerFactory().CreateLogger<AUBDigitalAcademy.Services.Implementations.FinalGradeService>());
        _pdfReportService = new AUBDigitalAcademy.Services.Implementations.PdfReportService();
        _userManager = userManager;
        _storageService = storageService;
    }

    [ActivatorUtilitiesConstructor]
    public AdminController(
        IAdminService adminService,
        IAdminOperationsService operationsService,
        UserManager<User> userManager,
        IAssignmentStorageService storageService,
        IFinalGradeService? finalGradeService = null,
        IPdfReportService? pdfReportService = null)
    {
        _adminService = adminService;
        _operationsService = operationsService;
        _userManager = userManager;
        _storageService = storageService;
        _finalGradeService = finalGradeService;
        _pdfReportService = pdfReportService ?? new AUBDigitalAcademy.Services.Implementations.PdfReportService();
    }

    private void ApplyOperationFeedback(AdminOperationResult result)
    {
        if (result.Success)
        {
            TempData["SuccessMessage"] = result.Message;
        }
        else
        {
            TempData["ErrorMessage"] = result.Message;
        }
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Executive Command Center";
        ViewData["ActivePage"] = "Dashboard";

        var fallbackName = User.Identity?.Name ?? "Administrator";
        var currentUserId = _userManager?.GetUserId(User);

        var model = _adminService != null
            ? await _adminService.GetDashboardAsync(currentUserId, fallbackName)
            : new AdminDashboardViewModel
            {
                CurrentDateFormatted = DateTime.Now.ToString("MMMM d, yyyy"),
                AdminFullName = fallbackName
            };

        return View(model);
    }

    [HttpGet]
    public IActionResult Dashboard()
    {
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public IActionResult Courses()
    {
        return RedirectToAction("Course", "Academic");
    }

    [HttpGet]
    public IActionResult Enrollments(string? studentId = null)
    {
        return RedirectToAction("Index", "Enrollment", new { studentId });
    }

    [HttpGet]
    public IActionResult Users(string? role = null, string? search = null, bool? status = null)
    {
        return RedirectToAction("Index", "User", new { role, search, status });
    }

    // ==========================================
    // PHASE 4 — FILE MANAGEMENT & SOFT DELETION
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Files(int page = 1, int pageSize = 20)
    {
        ViewData["Title"] = "File Management";
        ViewData["ActivePage"] = "Files";

        var viewModel = _adminService != null
            ? await _adminService.GetFilesPagedAsync(page, pageSize)
            : new AdminFileManagementViewModel();

        return View(viewModel);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SoftDeleteFile(int id, string? reason)
    {
        if (_adminService == null) return BadRequest("Service unavailable.");

        var currentUserId = _userManager?.GetUserId(User);
        var (success, message) = await _adminService.SoftDeleteFileAsync(id, reason, currentUserId);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Files));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreFile(int id)
    {
        if (_adminService == null) return BadRequest("Service unavailable.");

        var currentUserId = _userManager?.GetUserId(User);
        var (success, message) = await _adminService.RestoreFileAsync(id, currentUserId);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Files));
    }

    [HttpGet]
    [Route("Admin/Files/Download/{id:int}")]
    public async Task<IActionResult> DownloadAttachment(int id)
    {
        if (_adminService == null || _storageService == null) return NotFound("File service unavailable.");

        var attachment = await _adminService.GetAttachmentLocationAsync(id);
        if (attachment == null) return NotFound("Attachment record not found.");

        var fileResult = await _storageService.GetAssignmentFileAsync(attachment.Value.StoragePath, attachment.Value.OriginalFileName);
        if (fileResult == null || fileResult.Value.FileBytes == null)
        {
            return NotFound("Physical file not found on disk.");
        }

        return File(fileResult.Value.FileBytes, fileResult.Value.ContentType, fileResult.Value.DownloadFileName);
    }

    // ==========================================
    // SIDEBAR NAVIGATION COMPATIBILITY ROUTES
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Academic()
    {
        ViewData["Title"] = "Academic Management";
        ViewData["ActivePage"] = "Academic";

        var viewModel = _adminService != null
            ? await _adminService.GetAcademicOverviewAsync()
            : new AdminAcademicOverviewViewModel();

        return View(viewModel);
    }

    [HttpGet]
    public async Task<IActionResult> Exams(
        string? search = null,
        int? courseId = null,
        string? status = null,
        int page = 1,
        int pageSize = 20)
    {
        ViewData["Title"] = "Exam & Quiz Management";
        ViewData["ActivePage"] = "Exams";

        var viewModel = _adminService != null
            ? await _adminService.GetExamQuizOverviewAsync(search, courseId, status, page, pageSize)
            : new AdminExamQuizOverviewViewModel();

        ViewBag.Pagination = new PaginationViewModel
        {
            Page = viewModel.Page,
            PageSize = viewModel.PageSize,
            TotalCount = viewModel.FilteredTotalCount,
            Action = nameof(Exams),
            Controller = "Admin",
            ItemLabel = "exams & quizzes",
            RouteValues = new Dictionary<string, string?>
            {
                ["search"] = string.IsNullOrWhiteSpace(viewModel.Search) ? null : viewModel.Search,
                ["courseId"] = viewModel.CourseId?.ToString(),
                ["status"] = viewModel.SelectedStatus
            }
        };

        return View(viewModel);
    }

    [HttpGet]
    public async Task<IActionResult> Teachers(
        string? role = null,
        string? search = null,
        bool? status = null,
        int page = 1,
        int pageSize = 20)
    {
        ViewData["Title"] = "Teacher Management";
        ViewData["ActivePage"] = "Teachers";

        var viewModel = _adminService != null
            ? await _adminService.GetTeacherManagementAsync(role, search, status, page, pageSize)
            : new AdminTeacherManagementViewModel();

        ViewBag.Pagination = new PaginationViewModel
        {
            Page = viewModel.Page,
            PageSize = viewModel.PageSize,
            TotalCount = viewModel.FilteredTotalCount,
            Action = nameof(Teachers),
            Controller = "Admin",
            ItemLabel = "faculty members",
            RouteValues = new Dictionary<string, string?>
            {
                ["role"] = viewModel.SelectedRole,
                ["search"] = string.IsNullOrWhiteSpace(viewModel.Search) ? null : viewModel.Search,
                ["status"] = viewModel.Status?.ToString().ToLowerInvariant()
            }
        };

        return View(viewModel);
    }

    private string? GetCurrentAdminId() => _userManager?.GetUserId(User);

    [HttpGet]
    public async Task<IActionResult> Schedule(
        int? semesterId = null,
        DayOfWeek? dayOfWeek = null,
        ScheduleSessionType? sessionType = null)
    {
        ViewData["Title"] = "Academic Schedule";
        ViewData["ActivePage"] = "Schedule";

        var model = _operationsService != null
            ? await _operationsService.GetScheduleAsync(semesterId, dayOfWeek, sessionType)
            : new AdminScheduleViewModel();

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateScheduleSession(CreateScheduleInputModel input)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Schedule));

        var result = await _operationsService.CreateScheduleSessionAsync(input);
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Schedule));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleScheduleSession(int id)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Schedule));

        var result = await _operationsService.ToggleScheduleSessionAsync(id);
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Schedule));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteScheduleSession(int id)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Schedule));

        var result = await _operationsService.DeleteScheduleSessionAsync(id);
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Schedule));
    }

    [HttpGet]
    public async Task<IActionResult> Payments(
        string? search = null,
        PaymentStatus? status = null,
        PaymentMethod? method = null,
        int page = 1,
        int pageSize = 20)
    {
        ViewData["Title"] = "Fee Payments";
        ViewData["ActivePage"] = "Payments";

        var model = _operationsService != null
            ? await _operationsService.GetPaymentsPagedAsync(search, status, method, page, pageSize)
            : new AdminPaymentsViewModel();

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPayment(RecordPaymentInputModel input)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Payments));

        var result = await _operationsService.RecordPaymentAsync(input, GetCurrentAdminId());
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Payments));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePaymentStatus(int id, PaymentStatus status)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Payments));

        var result = await _operationsService.UpdatePaymentStatusAsync(id, status);
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Payments));
    }

    [HttpGet]
    public async Task<IActionResult> SearchStudents(string? term = null, string? studentId = null)
    {
        if (_operationsService == null)
        {
            return Json(Array.Empty<StudentSearchResultViewModel>());
        }

        var results = await _operationsService.SearchStudentsForPaymentAsync(term, studentId);
        return Json(results);
    }

    [HttpGet]
    public async Task<IActionResult> Invoices(
        string? search = null,
        InvoiceStatus? status = null,
        int? semesterId = null,
        int page = 1,
        int pageSize = 20)
    {
        ViewData["Title"] = "Billing Invoices";
        ViewData["ActivePage"] = "Invoices";

        var model = _operationsService != null
            ? await _operationsService.GetInvoicesPagedAsync(search, status, semesterId, page, pageSize)
            : new AdminInvoicesViewModel();

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateInvoice(CreateInvoiceInputModel input)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Invoices));

        var result = await _operationsService.CreateInvoiceAsync(input, GetCurrentAdminId());
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Invoices));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateSemesterInvoices(
        int semesterId,
        decimal amountDue,
        string? description,
        DateTime dueDate)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Invoices));

        var result = await _operationsService.GenerateSemesterInvoicesAsync(
            semesterId, amountDue, description, dueDate, GetCurrentAdminId());
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Invoices));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelInvoice(int id)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Invoices));

        var result = await _operationsService.CancelInvoiceAsync(id);
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Invoices));
    }

    [HttpGet]
    public async Task<IActionResult> Payroll(
        int? periodYear = null,
        int? periodMonth = null,
        PayrollStatus? status = null,
        string? search = null,
        int page = 1,
        int pageSize = 20)
    {
        ViewData["Title"] = "Teacher Payroll";
        ViewData["ActivePage"] = "Payroll";

        var model = _operationsService != null
            ? await _operationsService.GetPayrollPagedAsync(periodYear, periodMonth, status, search, page, pageSize)
            : new AdminPayrollViewModel();

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePayrollRecord(CreatePayrollInputModel input)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Payroll));

        var result = await _operationsService.CreatePayrollRecordAsync(input, GetCurrentAdminId());
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Payroll), new { periodYear = input.PeriodYear, periodMonth = input.PeriodMonth });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateMonthlyPayroll(
        int periodYear,
        int periodMonth,
        decimal teacherBaseSalary,
        decimal taBaseSalary,
        decimal perCourseAllowance)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Payroll));

        var result = await _operationsService.GenerateMonthlyPayrollAsync(
            periodYear, periodMonth, teacherBaseSalary, taBaseSalary, perCourseAllowance, GetCurrentAdminId());
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Payroll), new { periodYear, periodMonth });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePayrollStatus(int id, PayrollStatus status, string? referenceNumber = null)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Payroll));

        var result = await _operationsService.UpdatePayrollStatusAsync(id, status, referenceNumber, GetCurrentAdminId());
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Payroll));
    }

    [HttpGet]
    public async Task<IActionResult> Reports(int? semesterId = null, int? majorId = null)
    {
        ViewData["Title"] = "Reports & Analytics";
        ViewData["ActivePage"] = "Reports";

        var model = _operationsService != null
            ? await _operationsService.GetReportsAsync(semesterId, majorId)
            : new AdminReportsViewModel();

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> ExportReportsCsv(int? semesterId = null, int? majorId = null)
    {
        if (_operationsService == null) return NotFound();

        var csv = await _operationsService.ExportReportsCsvAsync(semesterId, majorId);
        var bytes = Encoding.UTF8.GetBytes(csv);
        var fileName = $"aub-academic-report-{DateTime.UtcNow:yyyyMMdd}.csv";
        return File(bytes, "text/csv; charset=utf-8", fileName);
    }

    [HttpGet]
    public async Task<IActionResult> LoginHistory(
        string? search = null,
        bool? isSuccess = null,
        string? method = null,
        int page = 1,
        int pageSize = 20)
    {
        ViewData["Title"] = "Login Audit History";
        ViewData["ActivePage"] = "LoginHistory";

        var model = _adminService != null
            ? await _adminService.GetLoginHistoryPagedAsync(search, isSuccess, method, page, pageSize)
            : new AdminLoginHistoryViewModel();

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Settings()
    {
        ViewData["Title"] = "System Settings";
        ViewData["ActivePage"] = "Settings";

        var model = _operationsService != null
            ? await _operationsService.GetSettingsAsync()
            : new AdminSettingsViewModel();

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSettings(AdminSettingsViewModel model)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Settings));

        var result = await _operationsService.UpdateSettingsAsync(model, GetCurrentAdminId());
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleLookupItem(int id)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Settings));

        var result = await _operationsService.ToggleLookupItemAsync(id);
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddLookupItem(string groupName, string code, string displayName, string? description)
    {
        if (_operationsService == null) return RedirectToAction(nameof(Settings));

        var result = await _operationsService.AddLookupItemAsync(groupName, code, displayName, description);
        ApplyOperationFeedback(result);
        return RedirectToAction(nameof(Settings));
    }

    // ==========================================
    // PHASE 6 — FINAL COURSE GRADES / TRANSCRIPTS
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> FinalGrades(
        int? semesterId = null,
        int? majorId = null,
        int? courseId = null,
        string? search = null,
        bool? isPublished = null,
        int page = 1,
        int pageSize = 20)
    {
        ViewData["Title"] = "Final Course Grades";
        ViewData["ActivePage"] = "FinalGrades";

        var model = _finalGradeService != null
            ? await _finalGradeService.GetAdminFinalGradesPagedAsync(semesterId, majorId, courseId, search, isPublished, page, pageSize)
            : new AdminFinalGradesViewModel();

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveFinalGrade(
        SaveFinalGradeInputModel model,
        int? semesterId = null,
        int? majorId = null,
        int? courseId = null,
        string? search = null,
        bool? isPublishedFilter = null,
        int page = 1)
    {
        if (_finalGradeService == null) return RedirectToAction(nameof(FinalGrades));

        var adminId = GetCurrentAdminId() ?? string.Empty;
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? "Invalid final grade input.";
        }
        else
        {
            var result = await _finalGradeService.SaveFinalGradeAsync(model, adminId, isAdmin: true);
            TempData[result.Success ? "SuccessMessage" : "ErrorMessage"] = result.Message;
        }

        return RedirectToAction(nameof(FinalGrades), new { semesterId, majorId, courseId, search, isPublished = isPublishedFilter, page });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PublishCourseFinalGrades(int courseId, bool publish = true)
    {
        if (_finalGradeService == null) return RedirectToAction(nameof(FinalGrades));

        var adminId = GetCurrentAdminId() ?? string.Empty;
        var result = await _finalGradeService.PublishCourseFinalGradesAsync(courseId, publish, adminId, isAdmin: true);
        TempData[result.Success ? "SuccessMessage" : "ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(FinalGrades), new { courseId });
    }

    [HttpGet]
    public async Task<IActionResult> ExportFinalGradesCsv(
        int? semesterId = null,
        int? majorId = null,
        int? courseId = null,
        string? search = null,
        bool? isPublished = null)
    {
        if (_finalGradeService == null) return NotFound();

        var rows = await _finalGradeService.GetAdminFinalGradesForExportAsync(semesterId, majorId, courseId, search, isPublished);
        var sb = new StringBuilder();
        sb.AppendLine("UniversityId,StudentName,StudentEmail,CourseCode,CourseTitle,Semester,Major,Score,MaxScore,Percentage,Result,Published,Remarks,GradedBy,GradedAtUtc,PublishedAtUtc");

        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(",",
                CsvEscape(r.UniversityId ?? ""),
                CsvEscape(r.StudentName),
                CsvEscape(r.StudentEmail),
                CsvEscape(r.CourseCode),
                CsvEscape(r.CourseTitle),
                CsvEscape(r.SemesterName),
                CsvEscape(r.MajorName),
                r.Score.ToString("0.##"),
                r.MaxScore.ToString("0.##"),
                r.Percentage.ToString("0.##"),
                r.IsPassed ? "Passed" : "Failed",
                r.IsPublished ? "Published" : "Draft",
                CsvEscape(r.Remarks ?? ""),
                CsvEscape(r.GradedByName ?? ""),
                r.GradedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                r.PublishedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? ""));
        }

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        return File(bytes, "text/csv; charset=utf-8", $"aub-final-grades-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv");
    }

    [HttpGet]
    [Route("Admin/StudentTranscript/{studentId}")]
    public async Task<IActionResult> StudentTranscript(string studentId, bool autoprint = false)
    {
        if (string.IsNullOrWhiteSpace(studentId) || _finalGradeService == null || _userManager == null)
        {
            return NotFound();
        }

        var student = await _userManager.FindByIdAsync(studentId);
        if (student == null)
        {
            TempData["ErrorMessage"] = "Student account not found.";
            return RedirectToAction(nameof(FinalGrades));
        }

        var model = await _finalGradeService.GetStudentTranscriptAsync(studentId);
        model.IsAdminView = true;
        model.AutoPrint = autoprint;

        ViewData["Title"] = $"Official Transcript - {model.StudentName}";
        ViewData["ActivePage"] = "FinalGrades";
        return View("StudentTranscript", model);
    }

    [HttpGet]
    [Route("Admin/ExportDashboardPdf")]
    public async Task<IActionResult> ExportDashboardPdf()
    {
        if (_adminService == null) return NotFound();

        var fallbackName = User.Identity?.Name ?? "Administrator";
        var currentUserId = _userManager?.GetUserId(User);
        var model = await _adminService.GetDashboardAsync(currentUserId, fallbackName);

        var pdfService = _pdfReportService ?? new AUBDigitalAcademy.Services.Implementations.PdfReportService();
        var bytes = pdfService.GenerateDashboardReportPdf(model);
        return File(bytes, "application/pdf", $"aub-dashboard-report-{DateTime.UtcNow:yyyyMMdd-HHmm}.pdf");
    }

    [HttpGet]
    [Route("Admin/ExportReportsPdf")]
    public async Task<IActionResult> ExportReportsPdf(int? semesterId = null, int? majorId = null)
    {
        if (_operationsService == null) return NotFound();

        var model = await _operationsService.GetReportsAsync(semesterId, majorId);
        var semesterLabel = semesterId.HasValue
            ? model.SemesterOptions.FirstOrDefault(o => o.Value == semesterId.Value.ToString())?.Text
            : null;
        var majorLabel = majorId.HasValue
            ? model.MajorOptions.FirstOrDefault(o => o.Value == majorId.Value.ToString())?.Text
            : null;

        var pdfService = _pdfReportService ?? new AUBDigitalAcademy.Services.Implementations.PdfReportService();
        var bytes = pdfService.GenerateAnalyticsReportPdf(model, semesterLabel, majorLabel);
        return File(bytes, "application/pdf", $"aub-analytics-report-{DateTime.UtcNow:yyyyMMdd-HHmm}.pdf");
    }

    [HttpGet]
    [Route("Admin/ExportStudentTranscriptPdf/{studentId}")]
    public async Task<IActionResult> ExportStudentTranscriptPdf(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId) || _finalGradeService == null || _userManager == null)
        {
            return NotFound();
        }

        var student = await _userManager.FindByIdAsync(studentId);
        if (student == null)
        {
            return NotFound();
        }

        var model = await _finalGradeService.GetStudentTranscriptAsync(studentId);
        model.IsAdminView = true;

        var pdfService = _pdfReportService ?? new AUBDigitalAcademy.Services.Implementations.PdfReportService();
        var bytes = pdfService.GenerateTranscriptPdf(model);
        var safeId = string.IsNullOrWhiteSpace(model.UniversityId) ? studentId : model.UniversityId;
        return File(bytes, "application/pdf", $"aub-transcript-{safeId}.pdf");
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        return value;
    }
}

