using AUBDigitalAcademy.Models.ViewModels;

namespace AUBDigitalAcademy.Services.Interfaces;

public interface IAdminService
{
    Task<AdminDashboardViewModel> GetDashboardAsync(string? currentUserId, string fallbackAdminName);
    Task<AdminFileManagementViewModel> GetFilesPagedAsync(int page = 1, int pageSize = 20);
    Task<(bool Success, string Message)> SoftDeleteFileAsync(int id, string? reason, string? currentUserId);
    Task<(bool Success, string Message)> RestoreFileAsync(int id, string? currentUserId);
    Task<(string StoragePath, string OriginalFileName)?> GetAttachmentLocationAsync(int id);
    Task<AdminLoginHistoryViewModel> GetLoginHistoryPagedAsync(
        string? search = null,
        bool? isSuccess = null,
        string? method = null,
        int page = 1,
        int pageSize = 20);
    Task<AdminTeacherManagementViewModel> GetTeacherManagementAsync(
        string? role = null,
        string? search = null,
        bool? status = null,
        int page = 1,
        int pageSize = 20);
    Task<AdminAcademicOverviewViewModel> GetAcademicOverviewAsync();
    Task<AdminExamQuizOverviewViewModel> GetExamQuizOverviewAsync(
        string? search = null,
        int? courseId = null,
        string? status = null,
        int page = 1,
        int pageSize = 20);
}
