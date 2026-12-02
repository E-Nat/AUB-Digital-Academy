using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.ViewModels;
using Microsoft.AspNetCore.Http;

namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Manages assignment definitions, student assignment detail views, and student submissions.
/// </summary>
public interface IAssignmentService
{
    Task<CurriculumOperationResult> CreateAssignmentAsync(AssignmentCreateViewModel model);

    Task<CurriculumOperationResult> UpdateAssignmentAsync(AssignmentEditViewModel model);

    Task<CurriculumOperationResult> DeleteAssignmentAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null);

    Task<AssignmentEditViewModel?> GetAssignmentByIdAsync(int courseItemId);

    Task<StudentAssignmentViewModel?> GetStudentAssignmentAsync(int courseId, int courseItemId, string studentId, bool allowAdminPreview = false);

    Task<(CurriculumOperationResult Result, AssignmentSubmission? Submission)> SubmitAssignmentAsync(
        int courseId,
        int courseItemId,
        string studentId,
        IFormFile? file,
        string? externalUrl,
        string? textResponse,
        IEnumerable<IFormFile>? files = null);
}
