using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.ViewModels;

namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Manages quizzes, question banks, student quiz attempts, draft answer auto-save, and evaluation/finalization.
/// </summary>
public interface IQuizService
{
    Task<CurriculumOperationResult> CreateQuizAsync(QuizCreateViewModel model);

    Task<CurriculumOperationResult> UpdateQuizAsync(QuizEditViewModel model);

    Task<CurriculumOperationResult> DeleteQuizAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null);

    Task<QuizEditViewModel?> GetQuizAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null);

    Task<Quiz?> GetQuizByIdAsync(int quizId);

    Task<QuizQuestionsViewModel?> GetQuizQuestionsAsync(int quizId);

    Task<CurriculumOperationResult> AddQuestionAsync(int quizId, QuestionViewModel model);

    Task<CurriculumOperationResult> UpdateQuestionAsync(QuestionViewModel model);

    Task<CurriculumOperationResult> DeleteQuestionAsync(int questionId, int? expectedQuizId = null);

    Task<QuestionViewModel?> GetQuestionByIdAsync(int questionId);

    Task<StudentQuizPlayerViewModel?> GetStudentQuizPlayerAsync(int courseId, int courseItemId, string studentId, bool allowAdminPreview = false);

    Task<(CurriculumOperationResult Result, QuizAttempt? Attempt)> StartNextQuizAttemptAsync(string studentId, int courseId, int courseItemId);

    Task<(CurriculumOperationResult Result, StudentQuizResultViewModel? Outcome)> SubmitQuizAsync(
        string studentId,
        int courseId,
        int courseItemId,
        Dictionary<int, int> selectedOptions,
        int? attemptId = null,
        bool requireActiveAttempt = false,
        Dictionary<int, string>? essayAnswers = null);

    Task<CurriculumOperationResult> SaveQuizAnswerAsync(
        string studentId,
        int courseId,
        int courseItemId,
        int attemptId,
        int questionId,
        int optionId);

    Task<CurriculumOperationResult> SaveQuizEssayAnswerAsync(
        string studentId,
        int courseId,
        int courseItemId,
        int attemptId,
        int questionId,
        string? answerText);

    Task<StudentQuizResultViewModel?> GetStudentQuizResultAsync(int courseId, int courseItemId, int submissionId, string studentId, bool allowAdminPreview = false);
}
