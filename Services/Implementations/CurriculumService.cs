using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Services.Implementations;

/// <summary>
/// Unified compatibility facade delegating curriculum, quiz, assignment, learning, and gradebook
/// operations to focused domain services.
/// </summary>
public class CurriculumService : ICurriculumService
{
    public static readonly TimeSpan QuizGracePeriod = QuizService.QuizGracePeriod;

    internal static DateTime EnsureUtcKind(DateTime value) => QuizService.EnsureUtcKind(value);
    internal static DateTime? EnsureUtcKind(DateTime? value) => QuizService.EnsureUtcKind(value);

    private readonly ICurriculumAuthoringService _authoring;
    private readonly IQuizService _quizzes;
    private readonly IAssignmentService _assignments;
    private readonly IStudentLearningService _learning;
    private readonly IGradebookService _gradebook;

    [ActivatorUtilitiesConstructor]
    public CurriculumService(
        ICurriculumAuthoringService authoring,
        IQuizService quizzes,
        IAssignmentService assignments,
        IStudentLearningService learning,
        IGradebookService gradebook)
    {
        _authoring = authoring;
        _quizzes = quizzes;
        _assignments = assignments;
        _learning = learning;
        _gradebook = gradebook;
    }

    public CurriculumService(
        ApplicationDbContext context,
        ILogger<CurriculumService> logger,
        IAssignmentStorageService? storageService = null,
        IHtmlSanitizationService? htmlSanitizer = null)
    {
        var sanitizer = htmlSanitizer ?? new HtmlSanitizationService();
        var learning = new StudentLearningService(context, NullLogger<StudentLearningService>.Instance, sanitizer);
        _authoring = new CurriculumAuthoringService(context, NullLogger<CurriculumAuthoringService>.Instance, sanitizer);
        _quizzes = new QuizService(context, NullLogger<QuizService>.Instance, learning);
        _assignments = new AssignmentService(context, NullLogger<AssignmentService>.Instance, learning, storageService, sanitizer);
        _learning = learning;
        _gradebook = new GradebookService(context, NullLogger<GradebookService>.Instance);
    }

    // Curriculum Authoring (Modules, Lessons, Books, Access Modes, Prerequisites)
    public Task<CourseCurriculumViewModel?> GetCurriculumAsync(int courseId) => _authoring.GetCurriculumAsync(courseId);
    public Task<IEnumerable<Chapter>> GetChaptersByCourseIdAsync(int courseId) => _authoring.GetChaptersByCourseIdAsync(courseId);
    public Task<List<CurriculumModuleViewModel>> GetModulesByCourseIdAsync(int courseId) => _authoring.GetModulesByCourseIdAsync(courseId);
    public Task<Chapter?> GetChapterByIdAsync(int chapterId) => _authoring.GetChapterByIdAsync(chapterId);
    public Task<CurriculumOperationResult> CreateChapterAsync(int courseId, string title, int? position = null) => _authoring.CreateChapterAsync(courseId, title, position);
    public Task<CurriculumOperationResult> CreateChapterAsync(ModuleCreateViewModel model) => _authoring.CreateChapterAsync(model);
    public Task<CurriculumOperationResult> UpdateChapterAsync(int chapterId, string title, int position, int? expectedCourseId = null) => _authoring.UpdateChapterAsync(chapterId, title, position, expectedCourseId);
    public Task<CurriculumOperationResult> UpdateChapterAsync(ModuleEditViewModel model) => _authoring.UpdateChapterAsync(model);
    public Task<CurriculumOperationResult> DeleteChapterAsync(int chapterId, int? expectedCourseId = null) => _authoring.DeleteChapterAsync(chapterId, expectedCourseId);
    public Task<IEnumerable<CurriculumItemViewModel>?> GetLessonsByChapterIdAsync(int chapterId) => _authoring.GetLessonsByChapterIdAsync(chapterId);
    public Task<IEnumerable<CurriculumItemViewModel>?> GetLessonsByModuleAsync(int moduleId) => _authoring.GetLessonsByModuleAsync(moduleId);
    public Task<LessonEditViewModel?> GetLessonAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null) => _authoring.GetLessonAsync(courseItemId, expectedChapterId, expectedCourseId);
    public Task<LessonEditViewModel?> GetLessonByIdAsync(int lessonId, int? expectedChapterId = null, int? expectedCourseId = null) => _authoring.GetLessonByIdAsync(lessonId, expectedChapterId, expectedCourseId);
    public Task<CurriculumOperationResult> CreateLessonAsync(int chapterId, string title, string? contentHtml = null, string? videoUrl = null, int? position = null, int? expectedCourseId = null) => _authoring.CreateLessonAsync(chapterId, title, contentHtml, videoUrl, position, expectedCourseId);
    public Task<CurriculumOperationResult> CreateLessonAsync(LessonCreateViewModel model) => _authoring.CreateLessonAsync(model);
    public Task<CurriculumOperationResult> UpdateLessonAsync(int courseItemId, string title, string? contentHtml, string? videoUrl, int position, int? expectedChapterId = null, int? expectedCourseId = null) => _authoring.UpdateLessonAsync(courseItemId, title, contentHtml, videoUrl, position, expectedChapterId, expectedCourseId);
    public Task<CurriculumOperationResult> UpdateLessonAsync(LessonEditViewModel model) => _authoring.UpdateLessonAsync(model);
    public Task<CurriculumOperationResult> DeleteLessonAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null) => _authoring.DeleteLessonAsync(courseItemId, expectedChapterId, expectedCourseId);
    public Task<int> GetNextChapterPositionAsync(int courseId) => _authoring.GetNextChapterPositionAsync(courseId);
    public Task<int> GetNextItemPositionAsync(int chapterId) => _authoring.GetNextItemPositionAsync(chapterId);
    public Task<CurriculumOperationResult> CreateBookAsync(BookCreateViewModel model) => _authoring.CreateBookAsync(model);
    public Task<CurriculumOperationResult> UpdateBookAsync(BookEditViewModel model) => _authoring.UpdateBookAsync(model);
    public Task<CurriculumOperationResult> DeleteBookAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null) => _authoring.DeleteBookAsync(courseItemId, expectedChapterId, expectedCourseId);
    public Task<BookEditViewModel?> GetBookByIdAsync(int courseItemId) => _authoring.GetBookByIdAsync(courseItemId);
    public Task<CourseAccessMode> GetCourseAccessModeAsync(int courseId) => _authoring.GetCourseAccessModeAsync(courseId);
    public Task<CurriculumOperationResult> UpdateCourseAccessModeAsync(int courseId, CourseAccessMode mode, string userId, bool isAdmin) => _authoring.UpdateCourseAccessModeAsync(courseId, mode, userId, isAdmin);
    public Task<List<int>> GetItemPrerequisiteIdsAsync(int courseItemId) => _authoring.GetItemPrerequisiteIdsAsync(courseItemId);
    public Task<CurriculumOperationResult> SetItemPrerequisitesAsync(int courseItemId, IEnumerable<int> requiredItemIds, string userId, bool isAdmin) => _authoring.SetItemPrerequisitesAsync(courseItemId, requiredItemIds, userId, isAdmin);

    // Quizzes & Question Banks
    public Task<CurriculumOperationResult> CreateQuizAsync(QuizCreateViewModel model) => _quizzes.CreateQuizAsync(model);
    public Task<CurriculumOperationResult> UpdateQuizAsync(QuizEditViewModel model) => _quizzes.UpdateQuizAsync(model);
    public Task<CurriculumOperationResult> DeleteQuizAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null) => _quizzes.DeleteQuizAsync(courseItemId, expectedChapterId, expectedCourseId);
    public Task<QuizEditViewModel?> GetQuizAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null) => _quizzes.GetQuizAsync(courseItemId, expectedChapterId, expectedCourseId);
    public Task<Quiz?> GetQuizByIdAsync(int quizId) => _quizzes.GetQuizByIdAsync(quizId);
    public Task<QuizQuestionsViewModel?> GetQuizQuestionsAsync(int quizId) => _quizzes.GetQuizQuestionsAsync(quizId);
    public Task<CurriculumOperationResult> AddQuestionAsync(int quizId, QuestionViewModel model) => _quizzes.AddQuestionAsync(quizId, model);
    public Task<CurriculumOperationResult> UpdateQuestionAsync(QuestionViewModel model) => _quizzes.UpdateQuestionAsync(model);
    public Task<CurriculumOperationResult> DeleteQuestionAsync(int questionId, int? expectedQuizId = null) => _quizzes.DeleteQuestionAsync(questionId, expectedQuizId);
    public Task<QuestionViewModel?> GetQuestionByIdAsync(int questionId) => _quizzes.GetQuestionByIdAsync(questionId);
    public Task<StudentQuizPlayerViewModel?> GetStudentQuizPlayerAsync(int courseId, int courseItemId, string studentId, bool allowAdminPreview = false) => _quizzes.GetStudentQuizPlayerAsync(courseId, courseItemId, studentId, allowAdminPreview);
    public Task<(CurriculumOperationResult Result, QuizAttempt? Attempt)> StartNextQuizAttemptAsync(string studentId, int courseId, int courseItemId) => _quizzes.StartNextQuizAttemptAsync(studentId, courseId, courseItemId);
    public Task<(CurriculumOperationResult Result, StudentQuizResultViewModel? Outcome)> SubmitQuizAsync(string studentId, int courseId, int courseItemId, Dictionary<int, int> selectedOptions, int? attemptId = null, bool requireActiveAttempt = false, Dictionary<int, string>? essayAnswers = null) => _quizzes.SubmitQuizAsync(studentId, courseId, courseItemId, selectedOptions, attemptId, requireActiveAttempt, essayAnswers);
    public Task<CurriculumOperationResult> SaveQuizAnswerAsync(string studentId, int courseId, int courseItemId, int attemptId, int questionId, int optionId) => _quizzes.SaveQuizAnswerAsync(studentId, courseId, courseItemId, attemptId, questionId, optionId);
    public Task<CurriculumOperationResult> SaveQuizEssayAnswerAsync(string studentId, int courseId, int courseItemId, int attemptId, int questionId, string? answerText) => _quizzes.SaveQuizEssayAnswerAsync(studentId, courseId, courseItemId, attemptId, questionId, answerText);
    public Task<StudentQuizResultViewModel?> GetStudentQuizResultAsync(int courseId, int courseItemId, int submissionId, string studentId, bool allowAdminPreview = false) => _quizzes.GetStudentQuizResultAsync(courseId, courseItemId, submissionId, studentId, allowAdminPreview);

    // Assignments
    public Task<CurriculumOperationResult> CreateAssignmentAsync(AssignmentCreateViewModel model) => _assignments.CreateAssignmentAsync(model);
    public Task<CurriculumOperationResult> UpdateAssignmentAsync(AssignmentEditViewModel model) => _assignments.UpdateAssignmentAsync(model);
    public Task<CurriculumOperationResult> DeleteAssignmentAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null) => _assignments.DeleteAssignmentAsync(courseItemId, expectedChapterId, expectedCourseId);
    public Task<AssignmentEditViewModel?> GetAssignmentByIdAsync(int courseItemId) => _assignments.GetAssignmentByIdAsync(courseItemId);
    public Task<StudentAssignmentViewModel?> GetStudentAssignmentAsync(int courseId, int courseItemId, string studentId, bool allowAdminPreview = false) => _assignments.GetStudentAssignmentAsync(courseId, courseItemId, studentId, allowAdminPreview);
    public Task<(CurriculumOperationResult Result, AssignmentSubmission? Submission)> SubmitAssignmentAsync(int courseId, int courseItemId, string studentId, IFormFile? file, string? externalUrl, string? textResponse, IEnumerable<IFormFile>? files = null) => _assignments.SubmitAssignmentAsync(courseId, courseItemId, studentId, file, externalUrl, textResponse, files);

    // Student Learning & Progress
    public Task<StudentLessonPlayerViewModel?> GetStudentLessonPlayerAsync(int courseId, int lessonId, string? studentId = null, bool allowAdminPreview = false) => _learning.GetStudentLessonPlayerAsync(courseId, lessonId, studentId, allowAdminPreview);
    public Task<int?> GetFirstLessonIdAsync(int courseId) => _learning.GetFirstLessonIdAsync(courseId);
    public Task<CurriculumOperationResult> MarkLessonCompleteAsync(string studentId, int courseId, int courseItemId) => _learning.MarkLessonCompleteAsync(studentId, courseId, courseItemId);
    public Task<VideoHeartbeatResult> RecordVideoHeartbeatAsync(string studentId, int courseId, int courseItemId, double currentPositionSeconds, double videoDurationSeconds, double segmentStartSeconds, double segmentEndSeconds, bool isPlaybackAdvance) => _learning.RecordVideoHeartbeatAsync(studentId, courseId, courseItemId, currentPositionSeconds, videoDurationSeconds, segmentStartSeconds, segmentEndSeconds, isPlaybackAdvance);
    public Task<int> GetStudentCompletedLessonsCountAsync(string studentId) => _learning.GetStudentCompletedLessonsCountAsync(studentId);
    public Task<Dictionary<int, (int TotalLessons, int CompletedLessons)>> GetStudentCoursesProgressAsync(string studentId, IEnumerable<int> courseIds) => _learning.GetStudentCoursesProgressAsync(studentId, courseIds);
    public Task<Dictionary<int, (int TotalVideoLessons, int CompletedVideoLessons, DateTime? LastActivityAt)>> GetStudentCoursesVideoProgressAsync(string studentId, IEnumerable<int> courseIds) => _learning.GetStudentCoursesVideoProgressAsync(studentId, courseIds);
    public Task<StudentBookViewModel?> GetStudentBookAsync(int courseId, int courseItemId, string studentId, bool allowAdminPreview = false) => _learning.GetStudentBookAsync(courseId, courseItemId, studentId, allowAdminPreview);
    public Task<(bool IsAccessible, List<string> MissingPrerequisites)> CheckItemAccessAsync(int courseItemId, string studentId, bool allowAdminPreview = false) => _learning.CheckItemAccessAsync(courseItemId, studentId, allowAdminPreview);
    public Task<(List<StudentPlayerModuleViewModel> Modules, int CompletedLessonsCount, int TotalLessonsCount, int ProgressPercentage)> BuildStudentCurriculumNavigationAsync(int courseId, string studentId, int currentCourseItemId, int currentChapterId, bool allowAdminPreview = false) => _learning.BuildStudentCurriculumNavigationAsync(courseId, studentId, currentCourseItemId, currentChapterId, allowAdminPreview);

    // Gradebook
    public Task<StudentGradesViewModel> GetStudentGradesAsync(string studentId, int? courseId = null) => _gradebook.GetStudentGradesAsync(studentId, courseId);
}
