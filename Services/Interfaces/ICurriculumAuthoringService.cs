using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;

namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Manages course curriculum structure: chapters/modules, lessons, books, access modes, and prerequisites.
/// </summary>
public interface ICurriculumAuthoringService
{
    Task<CourseCurriculumViewModel?> GetCurriculumAsync(int courseId);

    Task<IEnumerable<Chapter>> GetChaptersByCourseIdAsync(int courseId);

    Task<List<CurriculumModuleViewModel>> GetModulesByCourseIdAsync(int courseId);

    Task<Chapter?> GetChapterByIdAsync(int chapterId);

    Task<CurriculumOperationResult> CreateChapterAsync(int courseId, string title, int? position = null);

    Task<CurriculumOperationResult> CreateChapterAsync(ModuleCreateViewModel model);

    Task<CurriculumOperationResult> UpdateChapterAsync(int chapterId, string title, int position, int? expectedCourseId = null);

    Task<CurriculumOperationResult> UpdateChapterAsync(ModuleEditViewModel model);

    Task<CurriculumOperationResult> DeleteChapterAsync(int chapterId, int? expectedCourseId = null);

    Task<IEnumerable<CurriculumItemViewModel>?> GetLessonsByChapterIdAsync(int chapterId);

    Task<IEnumerable<CurriculumItemViewModel>?> GetLessonsByModuleAsync(int moduleId);

    Task<LessonEditViewModel?> GetLessonAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null);

    Task<LessonEditViewModel?> GetLessonByIdAsync(int lessonId, int? expectedChapterId = null, int? expectedCourseId = null);

    Task<CurriculumOperationResult> CreateLessonAsync(int chapterId, string title, string? contentHtml = null, string? videoUrl = null, int? position = null, int? expectedCourseId = null);

    Task<CurriculumOperationResult> CreateLessonAsync(LessonCreateViewModel model);

    Task<CurriculumOperationResult> UpdateLessonAsync(int courseItemId, string title, string? contentHtml, string? videoUrl, int position, int? expectedChapterId = null, int? expectedCourseId = null);

    Task<CurriculumOperationResult> UpdateLessonAsync(LessonEditViewModel model);

    Task<CurriculumOperationResult> DeleteLessonAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null);

    Task<int> GetNextChapterPositionAsync(int courseId);

    Task<int> GetNextItemPositionAsync(int chapterId);

    Task<CurriculumOperationResult> CreateBookAsync(BookCreateViewModel model);

    Task<CurriculumOperationResult> UpdateBookAsync(BookEditViewModel model);

    Task<CurriculumOperationResult> DeleteBookAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null);

    Task<BookEditViewModel?> GetBookByIdAsync(int courseItemId);

    Task<CourseAccessMode> GetCourseAccessModeAsync(int courseId);

    Task<CurriculumOperationResult> UpdateCourseAccessModeAsync(int courseId, CourseAccessMode mode, string userId, bool isAdmin);

    Task<List<int>> GetItemPrerequisiteIdsAsync(int courseItemId);

    Task<CurriculumOperationResult> SetItemPrerequisitesAsync(int courseItemId, IEnumerable<int> requiredItemIds, string userId, bool isAdmin);
}
