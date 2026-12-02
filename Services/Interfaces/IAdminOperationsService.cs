using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;

namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Implements administrative operations for Reports, Settings/Lookups, Schedule, Invoices, Payments, and Payroll.
/// </summary>
public interface IAdminOperationsService
{
    // Reports
    Task<AdminReportsViewModel> GetReportsAsync(int? semesterId = null, int? majorId = null);
    Task<string> ExportReportsCsvAsync(int? semesterId = null, int? majorId = null);

    // Settings & System Lookups
    Task<AdminSettingsViewModel> GetSettingsAsync();
    Task<AdminOperationResult> UpdateSettingsAsync(AdminSettingsViewModel model, string? adminUserId);
    Task<AdminOperationResult> ToggleLookupItemAsync(int id);
    Task<AdminOperationResult> AddLookupItemAsync(string groupName, string code, string displayName, string? description);

    // Academic Schedule
    Task<AdminScheduleViewModel> GetScheduleAsync(int? semesterId = null, DayOfWeek? dayOfWeek = null, ScheduleSessionType? sessionType = null);
    Task<AdminOperationResult> CreateScheduleSessionAsync(CreateScheduleInputModel input);
    Task<AdminOperationResult> ToggleScheduleSessionAsync(int id);
    Task<AdminOperationResult> DeleteScheduleSessionAsync(int id);

    // Billing & Invoices
    Task<AdminInvoicesViewModel> GetInvoicesPagedAsync(string? search = null, InvoiceStatus? status = null, int? semesterId = null, int page = 1, int pageSize = 20);
    Task<AdminOperationResult> CreateInvoiceAsync(CreateInvoiceInputModel input, string? adminUserId);
    Task<AdminOperationResult> GenerateSemesterInvoicesAsync(int semesterId, decimal amountDue, string? description, DateTime dueDate, string? adminUserId);
    Task<AdminOperationResult> CancelInvoiceAsync(int id);

    // Fee Payments
    Task<AdminPaymentsViewModel> GetPaymentsPagedAsync(string? search = null, PaymentStatus? status = null, PaymentMethod? method = null, int page = 1, int pageSize = 20);
    Task<List<StudentSearchResultViewModel>> SearchStudentsForPaymentAsync(string? term = null, string? studentId = null, int maxResults = 25);
    Task<AdminOperationResult> RecordPaymentAsync(RecordPaymentInputModel input, string? adminUserId);
    Task<AdminOperationResult> UpdatePaymentStatusAsync(int id, PaymentStatus status);

    // Teacher & TA Payroll
    Task<AdminPayrollViewModel> GetPayrollPagedAsync(int? periodYear = null, int? periodMonth = null, PayrollStatus? status = null, string? search = null, int page = 1, int pageSize = 20);
    Task<AdminOperationResult> CreatePayrollRecordAsync(CreatePayrollInputModel input, string? adminUserId);
    Task<AdminOperationResult> GenerateMonthlyPayrollAsync(int periodYear, int periodMonth, decimal teacherBaseSalary, decimal taBaseSalary, decimal perCourseAllowance, string? adminUserId);
    Task<AdminOperationResult> UpdatePayrollStatusAsync(int id, PayrollStatus status, string? referenceNumber, string? adminUserId);
}
