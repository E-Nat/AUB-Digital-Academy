using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using Microsoft.AspNetCore.Identity;

namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Handles academic domain lookups, hierarchy/ownership resolution, teaching assistant assignments,
/// and Category/Major/Semester management outside MVC controllers.
/// </summary>
public interface IAcademicLookupService
{
    Task<bool> IsCourseTeacherAsync(int courseId, string userId);

    Task<string?> GetCourseTeacherIdAsync(int courseId);

    Task<int?> ResolveCourseIdFromChapterAsync(int chapterId);

    Task<int?> ResolveCourseIdFromCourseItemAsync(int id, ItemType? expectedType = null, bool alsoCheckLessonId = false);

    Task<int?> ResolveCourseIdFromQuizAsync(int quizOrItemId, bool allowCourseItemId = false);

    Task<int?> ResolveCourseIdFromQuestionAsync(int questionId);

    Task<int?> GetQuizIdByCourseItemIdAsync(int courseItemId);

    Task PopulateCourseDropdownsAsync(ICourseDropdownOptions model, UserManager<User> userManager);

    Task<(bool TeacherExists, bool MajorExists, bool SemesterExists, bool CategoryExists)> ValidateCourseReferencesAsync(
        string? teacherId,
        int majorId,
        int semesterId,
        int? categoryId);

    // Teaching Assistants
    Task<CourseAssistantsPayload?> GetCourseAssistantsAsync(int courseId, UserManager<User> userManager);

    Task<AcademicLookupOperationResult> AssignCourseAssistantAsync(int courseId, string assistantId, UserManager<User> userManager);

    Task<AcademicLookupOperationResult> UnassignCourseAssistantAsync(int courseId, string assistantId);

    Task<(bool Success, bool NotFound, bool CanGrade, string Message)> ToggleAssistantCanGradeAsync(int courseId, string assistantId, bool canGrade);

    // Categories
    Task<List<Category>> GetCategoriesWithMajorsAsync();
    Task<AcademicLookupOperationResult> CreateCategoryAsync(string name);
    Task<AcademicLookupOperationResult> EditCategoryAsync(int id, string name);
    Task<AcademicLookupOperationResult> DeleteCategoryAsync(int id);

    // Majors
    Task<(List<Major> Majors, List<Category> Categories)> GetMajorsWithCategoriesAsync();
    Task<AcademicLookupOperationResult> CreateMajorAsync(string name, string code, int categoryId);
    Task<AcademicLookupOperationResult> EditMajorAsync(int id, string name, string code, int categoryId);
    Task<AcademicLookupOperationResult> DeleteMajorAsync(int id);

    // Semesters
    Task<List<Semester>> GetSemestersWithCoursesAsync();
    Task<AcademicLookupOperationResult> CreateSemesterAsync(string name, string code, DateTime startDate, DateTime endDate, bool isCurrent);
    Task<AcademicLookupOperationResult> EditSemesterAsync(int id, string name, string code, DateTime startDate, DateTime endDate, bool isCurrent);
    Task<AcademicLookupOperationResult> SetCurrentSemesterAsync(int id);
    Task<AcademicLookupOperationResult> DeleteSemesterAsync(int id);
}

public sealed record AcademicLookupOperationResult(bool Success, string Message, bool NotFound = false);

public sealed class CourseAssistantsPayload
{
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public string TeacherEmail { get; set; } = string.Empty;
    public List<CourseAssistantEntry> Assistants { get; set; } = new();
    public List<CourseAssistantCandidate> AvailableCandidates { get; set; } = new();
}

public sealed class CourseAssistantEntry
{
    public int id { get; set; }
    public string assistantId { get; set; } = string.Empty;
    public string name { get; set; } = string.Empty;
    public string email { get; set; } = string.Empty;
    public string universityId { get; set; } = string.Empty;
    public bool canGrade { get; set; }
    public string assignedAt { get; set; } = string.Empty;
}

public sealed class CourseAssistantCandidate
{
    public string id { get; set; } = string.Empty;
    public string name { get; set; } = string.Empty;
    public string email { get; set; } = string.Empty;
    public string universityId { get; set; } = string.Empty;
}
