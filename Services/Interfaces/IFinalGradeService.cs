using AUBDigitalAcademy.Models.ViewModels;

namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Manages official course final grades and student transcripts (separate from individual assessment attempts).
/// </summary>
public interface IFinalGradeService
{
    Task<CourseFinalGradesViewModel?> GetCourseFinalGradesAsync(int? courseId, string actorUserId, bool isAdmin);

    Task<FinalGradeOperationResult> SaveFinalGradeAsync(SaveFinalGradeInputModel model, string actorUserId, bool isAdmin);

    Task<FinalGradeOperationResult> AutoCalculateDraftGradesAsync(int courseId, string actorUserId, bool isAdmin);

    Task<FinalGradeOperationResult> PublishCourseFinalGradesAsync(int courseId, bool publish, string actorUserId, bool isAdmin);

    Task<AdminFinalGradesViewModel> GetAdminFinalGradesPagedAsync(
        int? semesterId = null,
        int? majorId = null,
        int? courseId = null,
        string? search = null,
        bool? isPublished = null,
        int page = 1,
        int pageSize = 20);

    Task<List<AdminFinalGradeRowViewModel>> GetAdminFinalGradesForExportAsync(
        int? semesterId = null,
        int? majorId = null,
        int? courseId = null,
        string? search = null,
        bool? isPublished = null);

    Task<StudentTranscriptViewModel> GetStudentTranscriptAsync(string studentId);
}
