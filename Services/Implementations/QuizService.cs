using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Services.Implementations;

public class QuizService : IQuizService
{
    /// <summary>
    /// Short documented server-side grace window (30s) to absorb network/auto-save latency
    /// right at timer expiration without allowing meaningful post-deadline solving.
    /// </summary>
    public static readonly TimeSpan QuizGracePeriod = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Ensures UTC <see cref="DateTimeKind"/> metadata is preserved without shifting ticks or applying timezone offsets.
    /// </summary>
    internal static DateTime EnsureUtcKind(DateTime value)
        => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    internal static DateTime? EnsureUtcKind(DateTime? value)
        => value.HasValue ? EnsureUtcKind(value.Value) : null;

    private readonly ApplicationDbContext _context;
    private readonly ILogger<QuizService> _logger;
    private readonly IStudentLearningService _studentLearningService;

    public QuizService(
        ApplicationDbContext context,
        ILogger<QuizService> logger,
        IStudentLearningService? studentLearningService = null)
    {
        _context = context;
        _logger = logger;
        _studentLearningService = studentLearningService ?? new StudentLearningService(context, NullLogger<StudentLearningService>.Instance);
    }
    // =========================================================================
    // STEP 4.3 QUIZ MANAGEMENT & STUDENT QUIZ PLAYER
    // =========================================================================

    public async Task<CurriculumOperationResult> CreateQuizAsync(QuizCreateViewModel model)
    {
        if (model == null) return CurriculumOperationResult.ValidationError("Invalid quiz submission data.");
        if (string.IsNullOrWhiteSpace(model.Title)) return CurriculumOperationResult.ValidationError("Quiz title is required.");
        if (model.ChapterId <= 0) return CurriculumOperationResult.ValidationError("Valid Module ID is required.");

        var chapter = await _context.Chapters
            .Include(ch => ch.Course)
            .FirstOrDefaultAsync(ch => ch.Id == model.ChapterId);

        if (chapter == null) return CurriculumOperationResult.NotFound("Module not found.");
        if (model.CourseId > 0 && chapter.CourseId != model.CourseId)
        {
            return CurriculumOperationResult.ValidationError("Module does not belong to the specified course.");
        }

        int position = model.Position ?? await CurriculumAuthoringService.ComputeNextItemPositionAsync(_context, model.ChapterId);

        var courseItem = new CourseItem
        {
            Title = model.Title.Trim(),
            Position = position,
            Type = ItemType.Quiz,
            ChapterId = model.ChapterId
        };
        _context.CourseItems.Add(courseItem);
        await _context.SaveChangesAsync();

        var quiz = new Quiz
        {
            CourseItemId = courseItem.Id,
            TimeLimitMinutes = model.TimeLimitMinutes > 0 ? model.TimeLimitMinutes : 30,
            PassingScore = model.PassingScore >= 0 ? model.PassingScore : 50.0,
            MaxAttempts = model.MaxAttempts > 0 ? model.MaxAttempts : 3,
            IsPublished = model.IsPublished
        };
        _context.Quizzes.Add(quiz);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Quiz ID {QuizId} created under CourseItem ID {CourseItemId} in Chapter {ChapterId}.",
            quiz.Id, courseItem.Id, model.ChapterId);

        return CurriculumOperationResult.Ok("Quiz created successfully.", courseItem.Id);
    }

    public async Task<CurriculumOperationResult> UpdateQuizAsync(QuizEditViewModel model)
    {
        if (model == null) return CurriculumOperationResult.ValidationError("Invalid quiz edit data.");
        if (string.IsNullOrWhiteSpace(model.Title)) return CurriculumOperationResult.ValidationError("Quiz title is required.");
        if (model.CourseItemId <= 0) return CurriculumOperationResult.ValidationError("Valid CourseItem ID is required.");

        var courseItem = await _context.CourseItems
            .Include(ci => ci.Quiz)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => ci.Id == model.CourseItemId && ci.Type == ItemType.Quiz);

        if (courseItem == null || courseItem.Quiz == null) return CurriculumOperationResult.NotFound("Quiz not found.");

        if (model.CourseId > 0 && courseItem.Chapter.CourseId != model.CourseId)
        {
            return CurriculumOperationResult.ValidationError("Quiz does not belong to the specified course.");
        }
        if (model.ChapterId > 0 && courseItem.ChapterId != model.ChapterId)
        {
            return CurriculumOperationResult.ValidationError("Quiz does not belong to the specified module.");
        }

        courseItem.Title = model.Title.Trim();
        courseItem.Position = model.Position;
        courseItem.Quiz.TimeLimitMinutes = model.TimeLimitMinutes > 0 ? model.TimeLimitMinutes : 30;
        courseItem.Quiz.PassingScore = model.PassingScore >= 0 ? model.PassingScore : 50.0;
        courseItem.Quiz.MaxAttempts = model.MaxAttempts > 0 ? model.MaxAttempts : 3;
        courseItem.Quiz.IsPublished = model.IsPublished;

        await _context.SaveChangesAsync();
        _logger.LogInformation("Quiz ID {QuizId} updated successfully.", courseItem.Quiz.Id);
        return CurriculumOperationResult.Ok("Quiz updated successfully.");
    }

    public async Task<CurriculumOperationResult> DeleteQuizAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null)
    {
        if (courseItemId <= 0) return CurriculumOperationResult.ValidationError("Invalid quiz item ID.");

        var courseItem = await _context.CourseItems
            .Include(ci => ci.Quiz)
                .ThenInclude(q => q!.Submissions)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Quiz);

        if (courseItem == null) return CurriculumOperationResult.NotFound("Quiz item not found.");

        if (expectedCourseId.HasValue && courseItem.Chapter.CourseId != expectedCourseId.Value)
        {
            return CurriculumOperationResult.ValidationError("Quiz item does not belong to the specified course.");
        }
        if (expectedChapterId.HasValue && courseItem.ChapterId != expectedChapterId.Value)
        {
            return CurriculumOperationResult.ValidationError("Quiz item does not belong to the specified module.");
        }

        if (courseItem.Quiz != null &&
            (courseItem.Quiz.Submissions.Any() || await _context.QuizAttempts.AnyAsync(qa => qa.QuizId == courseItem.Quiz.Id)))
        {
            _logger.LogWarning("Safe delete blocked for Quiz ID {QuizId}: Student submissions or attempts exist.", courseItem.Quiz.Id);
            return CurriculumOperationResult.Fail("Cannot delete this quiz because student submissions already exist. Preserving academic history.");
        }

        _context.CourseItems.Remove(courseItem);
        await _context.SaveChangesAsync();
        _logger.LogInformation("Quiz CourseItem ID {CourseItemId} safely deleted.", courseItemId);
        return CurriculumOperationResult.Ok("Quiz deleted successfully.");
    }

    public async Task<QuizEditViewModel?> GetQuizAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null)
    {
        if (courseItemId <= 0) return null;

        var courseItem = await _context.CourseItems
            .AsNoTracking()
            .Include(ci => ci.Quiz)
                .ThenInclude(q => q!.Questions)
                    .ThenInclude(qu => qu.Options)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Quiz);

        if (courseItem == null || courseItem.Quiz == null) return null;

        if (expectedCourseId.HasValue && courseItem.Chapter.CourseId != expectedCourseId.Value) return null;
        if (expectedChapterId.HasValue && courseItem.ChapterId != expectedChapterId.Value) return null;

        return new QuizEditViewModel
        {
            CourseItemId = courseItem.Id,
            QuizId = courseItem.Quiz.Id,
            ChapterId = courseItem.ChapterId,
            CourseId = courseItem.Chapter.CourseId,
            Title = courseItem.Title,
            Position = courseItem.Position,
            TimeLimitMinutes = courseItem.Quiz.TimeLimitMinutes,
            PassingScore = courseItem.Quiz.PassingScore,
            MaxAttempts = courseItem.Quiz.MaxAttempts,
            IsPublished = courseItem.Quiz.IsPublished,
            Questions = courseItem.Quiz.Questions
                .OrderBy(q => q.Order)
                .Select(q => new QuestionViewModel
                {
                    Id = q.Id,
                    QuizId = q.QuizId,
                    Text = q.Text,
                    Type = q.Type,
                    Points = q.Points,
                    Order = q.Order,
                    Options = q.Options.Select(o => new QuestionOptionViewModel
                    {
                        Id = o.Id,
                        QuestionId = o.QuestionId,
                        Text = o.Text,
                        IsCorrect = o.IsCorrect
                    }).ToList()
                }).ToList()
        };
    }

    public async Task<Quiz?> GetQuizByIdAsync(int quizId)
    {
        if (quizId <= 0) return null;

        return await _context.Quizzes
            .AsNoTracking()
            .Include(q => q.CourseItem)
                .ThenInclude(ci => ci.Chapter)
                    .ThenInclude(ch => ch.Course)
            .Include(q => q.Questions)
                .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(q => q.Id == quizId);
    }

    public async Task<QuizQuestionsViewModel?> GetQuizQuestionsAsync(int quizId)
    {
        if (quizId <= 0) return null;

        var quiz = await _context.Quizzes
            .AsNoTracking()
            .Include(q => q.CourseItem)
                .ThenInclude(ci => ci.Chapter)
                    .ThenInclude(ch => ch.Course)
            .Include(q => q.Questions.OrderBy(qu => qu.Order))
                .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(q => q.Id == quizId);

        if (quiz == null || quiz.CourseItem == null || quiz.CourseItem.Chapter == null) return null;

        return new QuizQuestionsViewModel
        {
            QuizId = quiz.Id,
            CourseItemId = quiz.CourseItemId,
            CourseId = quiz.CourseItem.Chapter.CourseId,
            CourseCode = quiz.CourseItem.Chapter.Course?.Code ?? "",
            CourseTitle = quiz.CourseItem.Chapter.Course?.Title ?? "",
            QuizTitle = quiz.CourseItem.Title,
            ChapterId = quiz.CourseItem.ChapterId,
            ChapterTitle = quiz.CourseItem.Chapter.Title,
            TimeLimitMinutes = quiz.TimeLimitMinutes,
            PassingScore = quiz.PassingScore,
            IsPublished = quiz.IsPublished,
            Questions = quiz.Questions
                .OrderBy(q => q.Order)
                .Select(q => new QuestionViewModel
                {
                    Id = q.Id,
                    QuizId = q.QuizId,
                    Text = q.Text,
                    Type = q.Type,
                    Points = q.Points,
                    Order = q.Order,
                    Options = q.Options.Select(o => new QuestionOptionViewModel
                    {
                        Id = o.Id,
                        QuestionId = o.QuestionId,
                        Text = o.Text,
                        IsCorrect = o.IsCorrect
                    }).ToList()
                }).ToList(),
            NewQuestion = new QuestionViewModel { QuizId = quiz.Id }
        };
    }

    private static (bool IsValid, string ErrorMessage, List<QuestionOptionViewModel> ValidOptions) ValidateQuestionOptions(
        QuestionType type,
        List<QuestionOptionViewModel>? rawOptions)
    {
        if (type == QuestionType.Essay)
        {
            return (true, string.Empty, new List<QuestionOptionViewModel>());
        }

        var validOptions = (rawOptions ?? new List<QuestionOptionViewModel>())
            .Where(o => !string.IsNullOrWhiteSpace(o.Text))
            .ToList();

        if (validOptions.Count < 2)
        {
            return (false, "A multiple-choice question must have at least two answer options.", validOptions);
        }

        if (validOptions.Count(o => o.IsCorrect) != 1)
        {
            return (false, "Exactly one correct answer option must be selected.", validOptions);
        }

        return (true, string.Empty, validOptions);
    }

    public async Task<CurriculumOperationResult> AddQuestionAsync(int quizId, QuestionViewModel model)
    {
        if (quizId <= 0) return CurriculumOperationResult.ValidationError("Invalid Quiz ID.");
        if (model == null) return CurriculumOperationResult.ValidationError("Question model is required.");
        if (string.IsNullOrWhiteSpace(model.Text)) return CurriculumOperationResult.ValidationError("Question text is required.");

        var quiz = await _context.Quizzes
            .Include(q => q.Questions)
            .FirstOrDefaultAsync(q => q.Id == quizId);

        if (quiz == null) return CurriculumOperationResult.NotFound("Quiz not found.");

        var (optionsValid, optionsError, validOptions) = ValidateQuestionOptions(model.Type, model.Options);
        if (!optionsValid)
        {
            return CurriculumOperationResult.ValidationError(optionsError);
        }

        int order = model.Order > 0 ? model.Order : quiz.Questions.Count + 1;

        var question = new Question
        {
            QuizId = quizId,
            Text = model.Text.Trim(),
            Type = model.Type,
            Points = model.Points > 0 ? model.Points : 1.0,
            Order = order
        };
        _context.Questions.Add(question);
        await _context.SaveChangesAsync();

        foreach (var opt in validOptions)
        {
            _context.QuestionOptions.Add(new QuestionOption
            {
                QuestionId = question.Id,
                Text = opt.Text.Trim(),
                IsCorrect = opt.IsCorrect
            });
        }

        if (validOptions.Count > 0)
        {
            await _context.SaveChangesAsync();
        }

        _logger.LogInformation("Question ID {QuestionId} (Type={QuestionType}) with {OptionCount} options added to Quiz ID {QuizId}.",
            question.Id, question.Type, validOptions.Count, quizId);

        return CurriculumOperationResult.Ok("Question added successfully.", question.Id);
    }

    public async Task<CurriculumOperationResult> UpdateQuestionAsync(QuestionViewModel model)
    {
        if (model == null || model.Id <= 0) return CurriculumOperationResult.ValidationError("Invalid question data.");
        if (string.IsNullOrWhiteSpace(model.Text)) return CurriculumOperationResult.ValidationError("Question text is required.");

        var question = await _context.Questions
            .Include(q => q.Options)
            .FirstOrDefaultAsync(q => q.Id == model.Id);

        if (question == null) return CurriculumOperationResult.NotFound("Question not found.");

        if (model.QuizId > 0 && question.QuizId != model.QuizId)
        {
            return CurriculumOperationResult.ValidationError("Question does not belong to the specified quiz.");
        }

        var (optionsValid, optionsError, validOptions) = ValidateQuestionOptions(model.Type, model.Options);
        if (!optionsValid)
        {
            return CurriculumOperationResult.ValidationError(optionsError);
        }

        question.Text = model.Text.Trim();
        question.Points = model.Points > 0 ? model.Points : 1.0;
        if (model.Order > 0) question.Order = model.Order;
        question.Type = model.Type;

        // Remove existing options and recreate (none for Essay) to avoid identity conflicts
        _context.QuestionOptions.RemoveRange(question.Options);
        foreach (var opt in validOptions)
        {
            _context.QuestionOptions.Add(new QuestionOption
            {
                QuestionId = question.Id,
                Text = opt.Text.Trim(),
                IsCorrect = opt.IsCorrect
            });
        }

        await _context.SaveChangesAsync();
        _logger.LogInformation("Question ID {QuestionId} (Type={QuestionType}) updated successfully.", question.Id, question.Type);
        return CurriculumOperationResult.Ok("Question updated successfully.");
    }

    public async Task<CurriculumOperationResult> DeleteQuestionAsync(int questionId, int? expectedQuizId = null)
    {
        if (questionId <= 0) return CurriculumOperationResult.ValidationError("Invalid Question ID.");

        var question = await _context.Questions
            .Include(q => q.Options)
            .FirstOrDefaultAsync(q => q.Id == questionId);

        if (question == null) return CurriculumOperationResult.NotFound("Question not found.");
        if (expectedQuizId.HasValue && question.QuizId != expectedQuizId.Value)
        {
            return CurriculumOperationResult.ValidationError("Question does not belong to the specified quiz.");
        }

        _context.Questions.Remove(question);
        await _context.SaveChangesAsync();
        _logger.LogInformation("Question ID {QuestionId} safely deleted.", questionId);
        return CurriculumOperationResult.Ok("Question deleted successfully.");
    }

    public async Task<QuestionViewModel?> GetQuestionByIdAsync(int questionId)
    {
        if (questionId <= 0) return null;

        var question = await _context.Questions
            .AsNoTracking()
            .Include(q => q.Options)
            .FirstOrDefaultAsync(q => q.Id == questionId);

        if (question == null) return null;

        return new QuestionViewModel
        {
            Id = question.Id,
            QuizId = question.QuizId,
            Text = question.Text,
            Type = question.Type,
            Points = question.Points,
            Order = question.Order,
            Options = question.Options.Select(o => new QuestionOptionViewModel
            {
                Id = o.Id,
                QuestionId = o.QuestionId,
                Text = o.Text,
                IsCorrect = o.IsCorrect
            }).ToList()
        };
    }

    public async Task<StudentQuizPlayerViewModel?> GetStudentQuizPlayerAsync(int courseId, int courseItemId, string studentId, bool allowAdminPreview = false)
    {
        if (courseId <= 0 || courseItemId <= 0 || string.IsNullOrWhiteSpace(studentId)) return null;

        // Enrollment check (bypassed only for explicit server-verified Admin preview)
        if (!allowAdminPreview)
        {
            var isEnrolled = await _context.Enrollments.AnyAsync(e => e.StudentId == studentId && e.CourseId == courseId);
            if (!isEnrolled)
            {
                _logger.LogWarning("GetStudentQuizPlayerAsync: Student {StudentId} is not enrolled in Course {CourseId}.", studentId, courseId);
                return null;
            }
        }

        var course = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Teacher)
            .Include(c => c.Chapters.OrderBy(ch => ch.Position).ThenBy(ch => ch.Id))
                .ThenInclude(ch => ch.CourseItems.OrderBy(ci => ci.Position).ThenBy(ci => ci.Id))
                    .ThenInclude(ci => ci.Lesson)
            .Include(c => c.Chapters)
                .ThenInclude(ch => ch.CourseItems)
                    .ThenInclude(ci => ci.Quiz)
                        .ThenInclude(q => q!.Questions.OrderBy(qu => qu.Order))
                            .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(c => c.Id == courseId);

        if (course == null) return null;

        // Locate Quiz CourseItem
        CourseItem? currentItem = null;
        Chapter? currentChapter = null;
        foreach (var ch in course.Chapters)
        {
            var item = ch.CourseItems.FirstOrDefault(ci => ci.Id == courseItemId && ci.Type == ItemType.Quiz && ci.Quiz != null);
            if (item != null)
            {
                currentItem = item;
                currentChapter = ch;
                break;
            }
        }

        if (currentItem == null || currentChapter == null || currentItem.Quiz == null)
        {
            _logger.LogWarning("GetStudentQuizPlayerAsync: Quiz CourseItem ID {CourseItemId} not found in Course {CourseId}.", courseItemId, courseId);
            return null;
        }

        var quiz = currentItem.Quiz;
        if (!quiz.IsPublished && !allowAdminPreview)
        {
            _logger.LogWarning("GetStudentQuizPlayerAsync: Student {StudentId} attempted to access unpublished Quiz {QuizId} (CourseItem {CourseItemId}).",
                studentId, quiz.Id, courseItemId);
            return null;
        }

        // Student submissions for this quiz
        var allSubmissions = await _context.QuizSubmissions
            .AsNoTracking()
            .Where(qs => qs.QuizId == quiz.Id && qs.StudentId == studentId)
            .OrderByDescending(qs => qs.SubmittedAt)
            .ThenByDescending(qs => qs.Id)
            .ToListAsync();

        var existingAttemptsMeta = await _context.QuizAttempts
            .AsNoTracking()
            .Where(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId)
            .OrderBy(qa => qa.AttemptNumber)
            .Select(qa => new { qa.AttemptNumber, qa.MaxAttemptsAllowed })
            .FirstOrDefaultAsync();

        var firstSubmission = allSubmissions.LastOrDefault();
        int effectiveMaxAttempts = firstSubmission != null && firstSubmission.MaxAttemptsAllowed > 0
            ? firstSubmission.MaxAttemptsAllowed
            : (existingAttemptsMeta != null && existingAttemptsMeta.MaxAttemptsAllowed > 0
                ? existingAttemptsMeta.MaxAttemptsAllowed
                : (quiz.MaxAttempts > 0 ? quiz.MaxAttempts : 3));

        var (isQuizAccessible, missingQuizPrereqs) = await _studentLearningService.CheckItemAccessAsync(currentItem.Id, studentId, allowAdminPreview);

        DateTime nowUtc = DateTime.UtcNow;
        QuizAttempt? activeAttempt = null;
        string? expiredAttemptNotice = null;

        if (!allowAdminPreview && isQuizAccessible)
        {
            activeAttempt = await _context.QuizAttempts
                .AsNoTracking()
                .Include(qa => qa.DraftAnswers)
                .FirstOrDefaultAsync(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId && qa.Status == QuizAttemptStatus.InProgress);

            DateTime? activeDeadlineUtc = EnsureUtcKind(activeAttempt?.DeadlineUtc);
            if (activeAttempt != null &&
                quiz.TimeLimitMinutes > 0 &&
                activeDeadlineUtc.HasValue &&
                nowUtc > activeDeadlineUtc.Value.Add(QuizGracePeriod))
            {
                var (finalizedResult, finalizedOutcome) = await FinalizeExpiredAttemptSafelyAsync(
                    courseId,
                    courseItemId,
                    currentItem.Title,
                    course.Code,
                    course.Title,
                    quiz,
                    studentId,
                    activeAttempt.Id,
                    nowUtc);

                if (finalizedResult.IsSuccess && finalizedOutcome != null)
                {
                    expiredAttemptNotice = $"Your previous attempt (#{activeAttempt.AttemptNumber}) expired and was automatically finalized using your saved pre-deadline answers (Score: {finalizedOutcome.Score}%).";
                }
                else if (finalizedResult.Status == CurriculumOperationStatus.Conflict)
                {
                    expiredAttemptNotice = $"Your previous attempt (#{activeAttempt.AttemptNumber}) expired and has been finalized.";
                }

                activeAttempt = null;
                allSubmissions = await _context.QuizSubmissions
                    .AsNoTracking()
                    .Where(qs => qs.QuizId == quiz.Id && qs.StudentId == studentId)
                    .OrderByDescending(qs => qs.SubmittedAt)
                    .ThenByDescending(qs => qs.Id)
                    .ToListAsync();
            }

            if (allSubmissions.Count == 0 && effectiveMaxAttempts > 0 && activeAttempt == null)
            {
                int maxAttemptNum = await _context.QuizAttempts
                    .AsNoTracking()
                    .Where(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId)
                    .Select(qa => (int?)qa.AttemptNumber)
                    .MaxAsync() ?? 0;

                activeAttempt = await CreateOrResumeInProgressAttemptAsync(
                    quiz,
                    studentId,
                    Math.Max(allSubmissions.Count, maxAttemptNum) + 1,
                    effectiveMaxAttempts,
                    nowUtc);
            }
        }

        var latestSubmission = allSubmissions.FirstOrDefault();
        var bestScore = allSubmissions.Any() ? allSubmissions.Max(s => s.Score) : (double?)null;

        int? latestCorrectQuestionsCount = null;
        int? latestTotalQuestionsCount = null;
        if (latestSubmission != null)
        {
            var latestAnswerStats = await _context.QuizSubmissionAnswers
                .AsNoTracking()
                .Where(a => a.QuizSubmissionId == latestSubmission.Id)
                .Select(a => a.IsCorrect)
                .ToListAsync();

            if (latestAnswerStats.Count > 0)
            {
                latestTotalQuestionsCount = latestAnswerStats.Count;
                latestCorrectQuestionsCount = latestAnswerStats.Count(isCorrect => isCorrect == true);
            }
            else
            {
                latestTotalQuestionsCount = quiz.Questions.Count;
                latestCorrectQuestionsCount = 0;
            }
        }

        // Query completed item IDs (all types for sidebar indicators) and lesson-only IDs for progress
        var completedRows = await _context.CourseProgresses
            .AsNoTracking()
            .Where(cp => cp.StudentId == studentId && cp.IsCompleted && cp.CourseItem.Chapter.CourseId == courseId)
            .Select(cp => new { cp.CourseItemId, cp.CourseItem.Type })
            .ToListAsync();
        var completedItemIds = completedRows.Select(x => x.CourseItemId).ToHashSet();
        var completedLessonCount = completedRows.Count(x => x.Type == ItemType.Lesson);

        var totalLessons = course.Chapters.SelectMany(ch => ch.CourseItems.Where(ci => ci.Type == ItemType.Lesson)).Count();
        var progressPct = totalLessons > 0 ? Math.Min(100, (int)Math.Round((double)completedLessonCount / totalLessons * 100)) : 0;

        var modules = course.Chapters
            .OrderBy(ch => ch.Position)
            .ThenBy(ch => ch.Id)
            .Select(ch => new StudentPlayerModuleViewModel
            {
                ModuleId = ch.Id,
                Title = ch.Title,
                Position = ch.Position,
                IsCurrentModule = ch.Id == currentChapter.Id,
                Lessons = ch.CourseItems
                    .Where(ci => (ci.Type == ItemType.Lesson && ci.Lesson != null) || (ci.Type == ItemType.Quiz && ci.Quiz != null && (ci.Quiz.IsPublished || allowAdminPreview)))
                    .OrderBy(ci => ci.Position)
                    .ThenBy(ci => ci.Id)
                    .Select(ci => new StudentPlayerLessonItemViewModel
                    {
                        CourseItemId = ci.Id,
                        LessonId = ci.Lesson?.Id ?? 0,
                        QuizId = ci.Quiz?.Id,
                        Type = ci.Type,
                        Title = ci.Title,
                        Position = ci.Position,
                        HasVideo = ci.Lesson != null && VideoStorageService.IsInternalVideoUrl(ci.Lesson.VideoUrl),
                        HasContent = ci.Lesson != null && !string.IsNullOrWhiteSpace(ci.Lesson.ContentHtml),
                        IsCurrent = ci.Id == currentItem.Id,
                        IsCompleted = completedItemIds.Contains(ci.Id)
                    }).ToList()
            }).ToList();

        DateTime? resolvedAttemptDeadlineUtc = EnsureUtcKind(activeAttempt?.DeadlineUtc);
        int? remainingSeconds = null;
        if (!allowAdminPreview && isQuizAccessible && resolvedAttemptDeadlineUtc.HasValue)
        {
            remainingSeconds = Math.Max(0, (int)Math.Floor((resolvedAttemptDeadlineUtc.GetValueOrDefault() - nowUtc).TotalSeconds));
        }

        var savedAnswers = activeAttempt?.DraftAnswers
            .Where(a => a.SelectedOptionId.HasValue)
            .ToDictionary(a => a.QuestionId, a => a.SelectedOptionId!.Value) ?? new Dictionary<int, int>();

        var savedEssayAnswers = activeAttempt?.DraftAnswers
            .Where(a => a.AnswerText != null)
            .ToDictionary(a => a.QuestionId, a => a.AnswerText!) ?? new Dictionary<int, string>();

        return new StudentQuizPlayerViewModel
        {
            CourseId = course.Id,
            CourseCode = course.Code,
            CourseTitle = course.Title,
            TeacherName = course.Teacher?.FullName ?? "Instructor",
            ModuleId = currentChapter.Id,
            ModuleTitle = currentChapter.Title,
            ModulePosition = currentChapter.Position,
            CourseItemId = currentItem.Id,
            QuizId = quiz.Id,
            QuizTitle = currentItem.Title,
            QuizPosition = currentItem.Position,
            TimeLimitMinutes = quiz.TimeLimitMinutes,
            RemainingSeconds = remainingSeconds,
            ActiveAttemptId = activeAttempt?.Id,
            AttemptStartedAtUtc = EnsureUtcKind(activeAttempt?.StartedAtUtc),
            AttemptDeadlineUtc = resolvedAttemptDeadlineUtc,
            ServerNowUtc = EnsureUtcKind(nowUtc),
            ExpiredAttemptNotice = expiredAttemptNotice,
            SavedAnswers = savedAnswers,
            SavedEssayAnswers = savedEssayAnswers,
            MaxAttempts = effectiveMaxAttempts,
            PassingScore = quiz.PassingScore,
            IsLocked = !isQuizAccessible,
            IsAdminPreview = allowAdminPreview,
            MissingPrerequisites = missingQuizPrereqs,
            IsPublished = quiz.IsPublished,
            HasSubmission = latestSubmission != null,
            AttemptCount = allSubmissions.Count,
            LatestSubmissionId = latestSubmission?.Id,
            LatestScore = latestSubmission?.Score,
            BestScore = bestScore,
            LatestIsPassed = latestSubmission?.IsPassed,
            LatestIsAutoFinalized = latestSubmission?.IsAutoFinalized ?? false,
            LatestRequiresManualGrading = latestSubmission?.RequiresManualGrading ?? false,
            LatestIsManualGradingCompleted = latestSubmission?.IsManualGradingCompleted ?? false,
            LatestCorrectQuestionsCount = latestCorrectQuestionsCount,
            LatestTotalQuestionsCount = latestTotalQuestionsCount,
            LatestSubmittedAt = latestSubmission?.SubmittedAt,
            CourseProgressPercentage = progressPct,
            CompletedLessonsCount = completedLessonCount,
            TotalLessonsCount = totalLessons,
            Questions = quiz.Questions
                .OrderBy(q => q.Order)
                .Select(q => new StudentQuizQuestionViewModel
                {
                    QuestionId = q.Id,
                    Text = q.Text,
                    Points = q.Points,
                    Order = q.Order,
                    Type = q.Type,
                    Options = q.Options
                        .Select(o => new StudentQuizOptionViewModel
                        {
                            OptionId = o.Id,
                            Text = o.Text
                        }).ToList()
                }).ToList(),
            Modules = modules
        };
    }

    public Task<CurriculumOperationResult> SaveQuizAnswerAsync(
        string studentId,
        int courseId,
        int courseItemId,
        int attemptId,
        int questionId,
        int optionId)
    {
        if (optionId <= 0)
        {
            return Task.FromResult(CurriculumOperationResult.ValidationError("Invalid quiz answer request parameters."));
        }

        return SaveQuizAnswerCoreAsync(studentId, courseId, courseItemId, attemptId, questionId, optionId, answerText: null, isEssay: false);
    }

    public Task<CurriculumOperationResult> SaveQuizEssayAnswerAsync(
        string studentId,
        int courseId,
        int courseItemId,
        int attemptId,
        int questionId,
        string? answerText)
    {
        return SaveQuizAnswerCoreAsync(studentId, courseId, courseItemId, attemptId, questionId, optionId: null, answerText: answerText, isEssay: true);
    }

    private async Task<CurriculumOperationResult> SaveQuizAnswerCoreAsync(
        string studentId,
        int courseId,
        int courseItemId,
        int attemptId,
        int questionId,
        int? optionId,
        string? answerText,
        bool isEssay)
    {
        if (string.IsNullOrWhiteSpace(studentId) || courseId <= 0 || courseItemId <= 0 || attemptId <= 0 || questionId <= 0)
        {
            return CurriculumOperationResult.ValidationError("Invalid quiz answer request parameters.");
        }

        var isEnrolled = await _context.Enrollments.AsNoTracking()
            .AnyAsync(e => e.StudentId == studentId && e.CourseId == courseId);
        if (!isEnrolled)
        {
            return CurriculumOperationResult.Forbidden("Student is not enrolled in this course.");
        }

        var (isQuizAccessible, missingPrereqs) = await _studentLearningService.CheckItemAccessAsync(courseItemId, studentId, allowAdminPreview: false);
        if (!isQuizAccessible)
        {
            return CurriculumOperationResult.Forbidden($"This quiz is locked by prerequisites: {string.Join(", ", missingPrereqs)}.");
        }

        var courseItem = await _context.CourseItems
            .AsNoTracking()
            .Include(ci => ci.Chapter)
                .ThenInclude(ch => ch.Course)
            .Include(ci => ci.Quiz)
                .ThenInclude(q => q!.Questions)
                    .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Quiz);

        if (courseItem == null || courseItem.Quiz == null || courseItem.Chapter == null || courseItem.Chapter.CourseId != courseId)
        {
            return CurriculumOperationResult.NotFound("Quiz not found.");
        }

        var quiz = courseItem.Quiz;
        if (!quiz.IsPublished)
        {
            return CurriculumOperationResult.NotFound("Quiz not found.");
        }

        var question = quiz.Questions.FirstOrDefault(q => q.Id == questionId);
        if (question == null)
        {
            return CurriculumOperationResult.ValidationError("Question does not belong to this quiz.");
        }

        string? normalizedEssayText = null;
        if (isEssay)
        {
            if (question.Type != QuestionType.Essay)
            {
                return CurriculumOperationResult.ValidationError("Question does not accept text essay responses.");
            }
            normalizedEssayText = NormalizeEssayAnswerText(answerText);
        }
        else
        {
            if (question.Type == QuestionType.Essay || !optionId.HasValue || !question.Options.Any(o => o.Id == optionId.Value))
            {
                return CurriculumOperationResult.ValidationError("Question or option does not belong to this quiz.");
            }
        }

        var attempt = await _context.QuizAttempts
            .AsNoTracking()
            .FirstOrDefaultAsync(qa => qa.Id == attemptId && qa.QuizId == quiz.Id && qa.StudentId == studentId);

        if (attempt == null)
        {
            return CurriculumOperationResult.NotFound("Quiz attempt not found.");
        }

        if (attempt.Status != QuizAttemptStatus.InProgress)
        {
            return CurriculumOperationResult.Conflict("This quiz attempt has already been finalized.", attempt.QuizSubmissionId);
        }

        var nowUtc = DateTime.UtcNow;
        DateTime? attemptDeadlineUtc = EnsureUtcKind(attempt.DeadlineUtc);
        if (quiz.TimeLimitMinutes > 0 && attemptDeadlineUtc.HasValue && nowUtc > attemptDeadlineUtc.Value.Add(QuizGracePeriod))
        {
            var (finalizedResult, _) = await FinalizeExpiredAttemptSafelyAsync(
                courseId,
                courseItemId,
                courseItem.Title,
                courseItem.Chapter.Course?.Code ?? "",
                courseItem.Chapter.Course?.Title ?? "",
                quiz,
                studentId,
                attempt.Id,
                nowUtc);

            return CurriculumOperationResult.Expired(
                "Quiz time limit has expired. Your saved pre-deadline answers have been finalized.",
                finalizedResult.EntityId);
        }

        var existingAnswer = await _context.QuizAttemptAnswers
            .FirstOrDefaultAsync(a => a.QuizAttemptId == attempt.Id && a.QuestionId == questionId);
        if (existingAnswer == null)
        {
            _context.QuizAttemptAnswers.Add(new QuizAttemptAnswer
            {
                QuizAttemptId = attempt.Id,
                QuestionId = questionId,
                SelectedOptionId = isEssay ? null : optionId,
                AnswerText = isEssay ? normalizedEssayText : null,
                UpdatedAtUtc = nowUtc
            });
        }
        else
        {
            existingAnswer.SelectedOptionId = isEssay ? null : optionId;
            existingAnswer.AnswerText = isEssay ? normalizedEssayText : null;
            existingAnswer.UpdatedAtUtc = nowUtc;
        }

        try
        {
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
        }
        catch (DbUpdateException ex) when (IsSqlUniqueConstraintViolation(ex))
        {
            _context.ChangeTracker.Clear();
            var concurrentAnswer = await _context.QuizAttemptAnswers
                .FirstOrDefaultAsync(a => a.QuizAttemptId == attempt.Id && a.QuestionId == questionId);
            if (concurrentAnswer != null)
            {
                concurrentAnswer.SelectedOptionId = isEssay ? null : optionId;
                concurrentAnswer.AnswerText = isEssay ? normalizedEssayText : null;
                concurrentAnswer.UpdatedAtUtc = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                _context.ChangeTracker.Clear();
            }
        }

        int remaining = attemptDeadlineUtc.HasValue
            ? Math.Max(0, (int)Math.Floor((attemptDeadlineUtc.Value - nowUtc).TotalSeconds))
            : 0;

        return CurriculumOperationResult.Success(
            attempt.Id,
            courseItem.Title,
            "Answer saved.",
            courseItemId,
            remaining);
    }

    private static string? NormalizeEssayAnswerText(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText)) return null;
        var trimmed = rawText.Trim();
        return trimmed.Length > 20000 ? trimmed[..20000] : trimmed;
    }

    public async Task<(CurriculumOperationResult Result, QuizAttempt? Attempt)> StartNextQuizAttemptAsync(
        string studentId,
        int courseId,
        int courseItemId)
    {
        if (string.IsNullOrWhiteSpace(studentId) || courseId <= 0 || courseItemId <= 0)
        {
            return (CurriculumOperationResult.ValidationError("Invalid quiz attempt request."), null);
        }

        var isEnrolled = await _context.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.StudentId == studentId && e.CourseId == courseId);
        if (!isEnrolled)
        {
            _logger.LogWarning("StartNextQuizAttemptAsync: Student {StudentId} is not enrolled in Course {CourseId}.", studentId, courseId);
            return (CurriculumOperationResult.Forbidden("Student is not enrolled in this course."), null);
        }

        var courseItem = await _context.CourseItems
            .AsNoTracking()
            .Include(ci => ci.Chapter)
                .ThenInclude(ch => ch.Course)
            .Include(ci => ci.Quiz)
                .ThenInclude(q => q!.Questions)
                    .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Quiz);

        if (courseItem == null || courseItem.Quiz == null || courseItem.Chapter == null || courseItem.Chapter.CourseId != courseId)
        {
            return (CurriculumOperationResult.NotFound("Quiz not found."), null);
        }

        var quiz = courseItem.Quiz;
        if (!quiz.IsPublished)
        {
            return (CurriculumOperationResult.NotFound("Quiz not found."), null);
        }

        var (isQuizAccessible, missingQuizPrereqs) = await _studentLearningService.CheckItemAccessAsync(courseItem.Id, studentId, allowAdminPreview: false);
        if (!isQuizAccessible)
        {
            return (CurriculumOperationResult.Forbidden($"This quiz is locked by prerequisites: {string.Join(", ", missingQuizPrereqs)}."), null);
        }

        var firstSubmission = await _context.QuizSubmissions
            .AsNoTracking()
            .Where(qs => qs.QuizId == quiz.Id && qs.StudentId == studentId)
            .OrderBy(qs => qs.SubmittedAt)
            .ThenBy(qs => qs.Id)
            .FirstOrDefaultAsync();

        var firstAttemptRecord = await _context.QuizAttempts
            .AsNoTracking()
            .Where(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId)
            .OrderBy(qa => qa.AttemptNumber)
            .FirstOrDefaultAsync();

        int effectiveMaxAttempts = firstSubmission != null && firstSubmission.MaxAttemptsAllowed > 0
            ? firstSubmission.MaxAttemptsAllowed
            : (firstAttemptRecord != null && firstAttemptRecord.MaxAttemptsAllowed > 0
                ? firstAttemptRecord.MaxAttemptsAllowed
                : (quiz.MaxAttempts > 0 ? quiz.MaxAttempts : 3));

        DateTime nowUtc = DateTime.UtcNow;

        var activeAttempt = await _context.QuizAttempts
            .AsNoTracking()
            .FirstOrDefaultAsync(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId && qa.Status == QuizAttemptStatus.InProgress);

        if (activeAttempt != null)
        {
            DateTime? activeDeadlineUtc = EnsureUtcKind(activeAttempt.DeadlineUtc);
            if (quiz.TimeLimitMinutes > 0 && activeDeadlineUtc.HasValue)
            {
                if (nowUtc > activeDeadlineUtc.Value.Add(QuizGracePeriod))
                {
                    await FinalizeExpiredAttemptSafelyAsync(
                        courseId,
                        courseItemId,
                        courseItem.Title,
                        courseItem.Chapter.Course?.Code ?? "",
                        courseItem.Chapter.Course?.Title ?? "",
                        quiz,
                        studentId,
                        activeAttempt.Id,
                        nowUtc);
                }
                else if (nowUtc > activeDeadlineUtc.Value)
                {
                    return (
                        CurriculumOperationResult.Conflict(
                            "Your current quiz attempt is still finalizing within the grace window. Please wait a few seconds and refresh.",
                            activeAttempt.Id),
                        null);
                }
                else
                {
                    return (CurriculumOperationResult.Ok("Active quiz attempt resumed.", activeAttempt.Id), activeAttempt);
                }
            }
            else
            {
                return (CurriculumOperationResult.Ok("Active quiz attempt resumed.", activeAttempt.Id), activeAttempt);
            }
        }

        // Re-check active attempts after any concurrent finalization
        activeAttempt = await _context.QuizAttempts
            .AsNoTracking()
            .FirstOrDefaultAsync(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId && qa.Status == QuizAttemptStatus.InProgress);
        if (activeAttempt != null)
        {
            DateTime? activeDeadlineUtc = EnsureUtcKind(activeAttempt.DeadlineUtc);
            if (quiz.TimeLimitMinutes > 0 && activeDeadlineUtc.HasValue && nowUtc > activeDeadlineUtc.Value)
            {
                return (
                    CurriculumOperationResult.Conflict(
                        "Your previous quiz attempt is finalizing. Please refresh in a moment.",
                        activeAttempt.Id),
                    null);
            }
            return (CurriculumOperationResult.Ok("Active quiz attempt resumed.", activeAttempt.Id), activeAttempt);
        }

        int submissionsCount = await _context.QuizSubmissions
            .AsNoTracking()
            .CountAsync(qs => qs.QuizId == quiz.Id && qs.StudentId == studentId);

        if (submissionsCount >= effectiveMaxAttempts)
        {
            _logger.LogWarning("StartNextQuizAttemptAsync: Student {StudentId} has reached MaxAttempts ({Max}) for Quiz {QuizId}.",
                studentId, effectiveMaxAttempts, quiz.Id);
            return (CurriculumOperationResult.Forbidden($"You have reached the maximum allowed attempts ({effectiveMaxAttempts}) for this quiz."), null);
        }

        int maxAttemptNum = await _context.QuizAttempts
            .AsNoTracking()
            .Where(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId)
            .Select(qa => (int?)qa.AttemptNumber)
            .MaxAsync() ?? 0;

        var createdOrResumed = await CreateOrResumeInProgressAttemptAsync(
            quiz,
            studentId,
            Math.Max(submissionsCount, maxAttemptNum) + 1,
            effectiveMaxAttempts,
            nowUtc);

        if (createdOrResumed == null)
        {
            return (CurriculumOperationResult.Forbidden($"You have reached the maximum allowed attempts ({effectiveMaxAttempts}) for this quiz."), null);
        }

        return (CurriculumOperationResult.Ok("Next quiz attempt started.", createdOrResumed.Id), createdOrResumed);
    }

    private async Task<QuizAttempt?> CreateOrResumeInProgressAttemptAsync(
        Quiz quiz,
        string studentId,
        int attemptNumber,
        int effectiveMaxAttempts,
        DateTime nowUtc)
    {
        var newAttempt = new QuizAttempt
        {
            QuizId = quiz.Id,
            StudentId = studentId,
            AttemptNumber = attemptNumber,
            Status = QuizAttemptStatus.InProgress,
            StartedAtUtc = nowUtc,
            DeadlineUtc = quiz.TimeLimitMinutes > 0 ? nowUtc.AddMinutes(quiz.TimeLimitMinutes) : null,
            MaxAttemptsAllowed = effectiveMaxAttempts
        };

        _context.QuizAttempts.Add(newAttempt);
        try
        {
            await _context.SaveChangesAsync();
            _context.Entry(newAttempt).State = EntityState.Detached;
            return newAttempt;
        }
        catch (DbUpdateException ex) when (IsSqlUniqueConstraintViolation(ex))
        {
            _context.Entry(newAttempt).State = EntityState.Detached;
            var existingActive = await _context.QuizAttempts
                .AsNoTracking()
                .Include(qa => qa.DraftAnswers)
                .FirstOrDefaultAsync(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId && qa.Status == QuizAttemptStatus.InProgress);

            if (existingActive != null)
            {
                return existingActive;
            }

            int refreshedSubmissions = await _context.QuizSubmissions
                .AsNoTracking()
                .CountAsync(qs => qs.QuizId == quiz.Id && qs.StudentId == studentId);

            if (refreshedSubmissions < effectiveMaxAttempts)
            {
                int refreshedMaxAttemptNum = await _context.QuizAttempts
                    .AsNoTracking()
                    .Where(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId)
                    .Select(qa => (int?)qa.AttemptNumber)
                    .MaxAsync() ?? 0;

                var retryAttempt = new QuizAttempt
                {
                    QuizId = quiz.Id,
                    StudentId = studentId,
                    AttemptNumber = Math.Max(refreshedSubmissions, refreshedMaxAttemptNum) + 1,
                    Status = QuizAttemptStatus.InProgress,
                    StartedAtUtc = nowUtc,
                    DeadlineUtc = quiz.TimeLimitMinutes > 0 ? nowUtc.AddMinutes(quiz.TimeLimitMinutes) : null,
                    MaxAttemptsAllowed = effectiveMaxAttempts
                };
                _context.QuizAttempts.Add(retryAttempt);
                try
                {
                    await _context.SaveChangesAsync();
                    _context.Entry(retryAttempt).State = EntityState.Detached;
                    return retryAttempt;
                }
                catch (DbUpdateException retryEx) when (IsSqlUniqueConstraintViolation(retryEx))
                {
                    _context.Entry(retryAttempt).State = EntityState.Detached;
                    return await _context.QuizAttempts
                        .AsNoTracking()
                        .Include(qa => qa.DraftAnswers)
                        .FirstOrDefaultAsync(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId && qa.Status == QuizAttemptStatus.InProgress);
                }
            }

            return null;
        }
    }

    public async Task<(CurriculumOperationResult Result, StudentQuizResultViewModel? Outcome)> SubmitQuizAsync(
        string studentId,
        int courseId,
        int courseItemId,
        Dictionary<int, int> selectedOptions,
        int? attemptId = null,
        bool requireActiveAttempt = false,
        Dictionary<int, string>? essayAnswers = null)
    {
        if (string.IsNullOrWhiteSpace(studentId))
        {
            return (CurriculumOperationResult.ValidationError("Student ID is required."), null);
        }

        if (courseId <= 0 || courseItemId <= 0)
        {
            return (CurriculumOperationResult.ValidationError("Invalid course or quiz item ID."), null);
        }

        // Enrollment check
        var isEnrolled = await _context.Enrollments.AsNoTracking().AnyAsync(e => e.StudentId == studentId && e.CourseId == courseId);
        if (!isEnrolled)
        {
            _logger.LogWarning("SubmitQuizAsync: Student {StudentId} is not enrolled in Course {CourseId}.", studentId, courseId);
            return (CurriculumOperationResult.Forbidden("Student is not enrolled in this course."), null);
        }

        var courseItem = await _context.CourseItems
            .AsNoTracking()
            .Include(ci => ci.Chapter)
                .ThenInclude(ch => ch.Course)
            .Include(ci => ci.Quiz)
                .ThenInclude(q => q!.Questions)
                    .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Quiz);

        if (courseItem == null || courseItem.Quiz == null || courseItem.Chapter == null)
        {
            return (CurriculumOperationResult.NotFound("Quiz not found."), null);
        }

        if (courseItem.Chapter.CourseId != courseId)
        {
            return (CurriculumOperationResult.ValidationError("Quiz does not belong to the specified course."), null);
        }

        var quiz = courseItem.Quiz;
        if (!quiz.IsPublished)
        {
            _logger.LogWarning("SubmitQuizAsync: Student {StudentId} attempted to submit unpublished Quiz {QuizId} (CourseItem {CourseItemId}).",
                studentId, quiz.Id, courseItemId);
            return (CurriculumOperationResult.NotFound("Quiz not found."), null);
        }

        string courseCode = courseItem.Chapter.Course?.Code ?? "";
        string courseTitle = courseItem.Chapter.Course?.Title ?? "";
        DateTime nowUtc = DateTime.UtcNow;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            // Query student's first attempt to determine effective MaxAttempts (future-only limit rule)
            var firstSubmission = await _context.QuizSubmissions
                .AsNoTracking()
                .Where(qs => qs.QuizId == quiz.Id && qs.StudentId == studentId)
                .OrderBy(qs => qs.SubmittedAt)
                .ThenBy(qs => qs.Id)
                .FirstOrDefaultAsync();

            var firstAttemptRecord = await _context.QuizAttempts
                .AsNoTracking()
                .Where(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId)
                .OrderBy(qa => qa.AttemptNumber)
                .FirstOrDefaultAsync();

            int effectiveMaxAttempts = firstSubmission != null && firstSubmission.MaxAttemptsAllowed > 0
                ? firstSubmission.MaxAttemptsAllowed
                : (firstAttemptRecord != null && firstAttemptRecord.MaxAttemptsAllowed > 0
                    ? firstAttemptRecord.MaxAttemptsAllowed
                    : (quiz.MaxAttempts > 0 ? quiz.MaxAttempts : 3));

            var existingAttemptsCount = await _context.QuizSubmissions
                .AsNoTracking()
                .CountAsync(qs => qs.QuizId == quiz.Id && qs.StudentId == studentId);

            QuizAttempt? attempt;
            if (attemptId.HasValue)
            {
                attempt = await _context.QuizAttempts
                    .AsNoTracking()
                    .Include(qa => qa.DraftAnswers)
                    .FirstOrDefaultAsync(qa => qa.Id == attemptId.Value && qa.QuizId == quiz.Id && qa.StudentId == studentId);

                if (attempt == null)
                {
                    await transaction.RollbackAsync();
                    return (CurriculumOperationResult.ValidationError("Quiz attempt not found."), null);
                }

                if (attempt.Status != QuizAttemptStatus.InProgress)
                {
                    await transaction.RollbackAsync();
                    return (CurriculumOperationResult.Conflict("This quiz attempt has already been finalized.", attempt.QuizSubmissionId), null);
                }
            }
            else
            {
                attempt = await _context.QuizAttempts
                    .AsNoTracking()
                    .Include(qa => qa.DraftAnswers)
                    .FirstOrDefaultAsync(qa => qa.QuizId == quiz.Id && qa.StudentId == studentId && qa.Status == QuizAttemptStatus.InProgress);

                if (attempt == null)
                {
                    if (requireActiveAttempt)
                    {
                        await transaction.RollbackAsync();
                        if (existingAttemptsCount >= effectiveMaxAttempts)
                        {
                            return (CurriculumOperationResult.Forbidden($"You have reached the maximum allowed attempts ({effectiveMaxAttempts}) for this quiz."), null);
                        }
                        return (CurriculumOperationResult.ValidationError("No active quiz attempt was found. Please open the quiz before submitting."), null);
                    }

                    if (existingAttemptsCount >= effectiveMaxAttempts)
                    {
                        await transaction.RollbackAsync();
                        _logger.LogWarning("SubmitQuizAsync: Student {StudentId} has reached MaxAttempts ({Max}) for Quiz {QuizId}.",
                            studentId, effectiveMaxAttempts, quiz.Id);
                        return (CurriculumOperationResult.Forbidden($"You have reached the maximum allowed attempts ({effectiveMaxAttempts}) for this quiz."), null);
                    }

                    attempt = new QuizAttempt
                    {
                        QuizId = quiz.Id,
                        StudentId = studentId,
                        AttemptNumber = existingAttemptsCount + 1,
                        Status = QuizAttemptStatus.InProgress,
                        StartedAtUtc = nowUtc,
                        DeadlineUtc = quiz.TimeLimitMinutes > 0 ? nowUtc.AddMinutes(quiz.TimeLimitMinutes) : null,
                        MaxAttemptsAllowed = effectiveMaxAttempts
                    };
                }
            }

            if (existingAttemptsCount >= effectiveMaxAttempts)
            {
                await transaction.RollbackAsync();
                _logger.LogWarning("SubmitQuizAsync: Student {StudentId} has reached MaxAttempts ({Max}) for Quiz {QuizId}.",
                    studentId, effectiveMaxAttempts, quiz.Id);
                return (CurriculumOperationResult.Forbidden($"You have reached the maximum allowed attempts ({effectiveMaxAttempts}) for this quiz."), null);
            }

            DateTime? attemptDeadlineUtc = EnsureUtcKind(attempt.DeadlineUtc);
            bool isExpired = quiz.TimeLimitMinutes > 0 &&
                             attemptDeadlineUtc.HasValue &&
                             nowUtc > attemptDeadlineUtc.Value.Add(QuizGracePeriod);

            Dictionary<int, int> answersToGrade;
            Dictionary<int, string> essayAnswersToSave;
            if (isExpired)
            {
                // Reject late POST payload; grade ONLY pre-deadline saved draft answers
                (answersToGrade, essayAnswersToSave) = ExtractDraftAnswers(attempt.DraftAnswers);

                _logger.LogWarning("SubmitQuizAsync expired: Student {StudentId}, Quiz {QuizId}, Attempt {AttemptId}, Deadline {DeadlineUtc}, Now {NowUtc}. Finalizing from {DraftCount} saved pre-deadline answer(s).",
                    studentId, quiz.Id, attempt.Id, attempt.DeadlineUtc, nowUtc, answersToGrade.Count + essayAnswersToSave.Count);
            }
            else
            {
                answersToGrade = selectedOptions ?? new Dictionary<int, int>();
                essayAnswersToSave = essayAnswers ?? new Dictionary<int, string>();
            }

            var outcome = await FinalizeAttemptInCurrentTransactionAsync(
                courseId,
                courseItemId,
                courseItem.Title,
                courseCode,
                courseTitle,
                quiz,
                studentId,
                attempt,
                answersToGrade,
                isAutoFinalized: isExpired,
                nowUtc: nowUtc,
                existingAttemptsCount: existingAttemptsCount,
                effectiveMaxAttempts: effectiveMaxAttempts,
                essayAnswers: essayAnswersToSave);

            if (outcome == null)
            {
                await transaction.RollbackAsync();
                int? existingSubId = attempt.Id > 0
                    ? await _context.QuizAttempts.AsNoTracking().Where(qa => qa.Id == attempt.Id).Select(qa => qa.QuizSubmissionId).FirstOrDefaultAsync()
                    : null;
                return (CurriculumOperationResult.Conflict("This quiz attempt has already been finalized.", existingSubId), null);
            }

            await transaction.CommitAsync();

            await TryDispatchQuizNotificationAsync(studentId, courseId, courseItemId, courseItem.Title, outcome.Score, outcome.IsPassed, outcome.RequiresManualGrading);

            if (isExpired)
            {
                return (
                    CurriculumOperationResult.Expired(
                        "Quiz time limit has expired. Late answers were rejected and your attempt was finalized using your pre-deadline saved answers.",
                        outcome.SubmissionId),
                    outcome);
            }

            _logger.LogInformation("Student {StudentId} submitted Quiz ID {QuizId} (Submission ID {SubmissionId}, Attempt {Attempt}/{Max}): Score={Score}%, IsPassed={IsPassed}.",
                studentId, quiz.Id, outcome.SubmissionId, outcome.AttemptNumber, effectiveMaxAttempts, outcome.Score, outcome.IsPassed);

            return (CurriculumOperationResult.Ok("Quiz submitted successfully.", outcome.SubmissionId), outcome);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync();
            _context.ChangeTracker.Clear();
            int? existingSubId = attemptId.HasValue
                ? await _context.QuizAttempts.AsNoTracking().Where(qa => qa.Id == attemptId.Value).Select(qa => qa.QuizSubmissionId).FirstOrDefaultAsync()
                : null;
            return (CurriculumOperationResult.Conflict("This quiz attempt has already been finalized.", existingSubId), null);
        }
        catch (DbUpdateException ex) when (IsSqlUniqueConstraintViolation(ex))
        {
            await transaction.RollbackAsync();
            _context.ChangeTracker.Clear();
            int? existingSubId = attemptId.HasValue
                ? await _context.QuizAttempts.AsNoTracking().Where(qa => qa.Id == attemptId.Value).Select(qa => qa.QuizSubmissionId).FirstOrDefaultAsync()
                : null;
            return (CurriculumOperationResult.Conflict("A concurrent submission for this quiz attempt is already finalized.", existingSubId), null);
        }
    }

    private static (Dictionary<int, int> Options, Dictionary<int, string> Essays) ExtractDraftAnswers(IEnumerable<QuizAttemptAnswer>? drafts)
    {
        if (drafts == null)
        {
            return (new Dictionary<int, int>(), new Dictionary<int, string>());
        }

        var draftList = drafts.ToList();
        var options = draftList
            .Where(a => a.SelectedOptionId.HasValue)
            .ToDictionary(a => a.QuestionId, a => a.SelectedOptionId!.Value);
        var essays = draftList
            .Where(a => a.AnswerText != null)
            .ToDictionary(a => a.QuestionId, a => a.AnswerText!);
        return (options, essays);
    }

    private async Task<(CurriculumOperationResult Result, StudentQuizResultViewModel? Outcome)> FinalizeExpiredAttemptSafelyAsync(
        int courseId,
        int courseItemId,
        string quizTitle,
        string courseCode,
        string courseTitle,
        Quiz quiz,
        string studentId,
        int attemptId,
        DateTime nowUtc)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            var attempt = await _context.QuizAttempts
                .AsNoTracking()
                .Include(qa => qa.DraftAnswers)
                .FirstOrDefaultAsync(qa => qa.Id == attemptId && qa.QuizId == quiz.Id && qa.StudentId == studentId);

            if (attempt == null)
            {
                await transaction.RollbackAsync();
                return (CurriculumOperationResult.NotFound("Quiz attempt not found."), null);
            }

            if (attempt.Status != QuizAttemptStatus.InProgress)
            {
                await transaction.RollbackAsync();
                return (CurriculumOperationResult.Conflict("This quiz attempt has already been finalized.", attempt.QuizSubmissionId), null);
            }

            var existingAttemptsCount = await _context.QuizSubmissions
                .AsNoTracking()
                .CountAsync(qs => qs.QuizId == quiz.Id && qs.StudentId == studentId);

            int effectiveMaxAttempts = attempt.MaxAttemptsAllowed > 0
                ? attempt.MaxAttemptsAllowed
                : (quiz.MaxAttempts > 0 ? quiz.MaxAttempts : 3);

            var (draftMap, draftEssayMap) = ExtractDraftAnswers(attempt.DraftAnswers);

            var outcome = await FinalizeAttemptInCurrentTransactionAsync(
                courseId,
                courseItemId,
                quizTitle,
                courseCode,
                courseTitle,
                quiz,
                studentId,
                attempt,
                draftMap,
                isAutoFinalized: true,
                nowUtc: nowUtc,
                existingAttemptsCount: existingAttemptsCount,
                effectiveMaxAttempts: effectiveMaxAttempts,
                essayAnswers: draftEssayMap);

            if (outcome == null)
            {
                await transaction.RollbackAsync();
                var existingSubId = await _context.QuizAttempts
                    .AsNoTracking()
                    .Where(qa => qa.Id == attemptId)
                    .Select(qa => qa.QuizSubmissionId)
                    .FirstOrDefaultAsync();
                return (CurriculumOperationResult.Conflict("Quiz attempt already finalized.", existingSubId), null);
            }

            await transaction.CommitAsync();

            await TryDispatchQuizNotificationAsync(studentId, courseId, courseItemId, quizTitle, outcome.Score, outcome.IsPassed, outcome.RequiresManualGrading);

            return (CurriculumOperationResult.Ok("Expired quiz attempt auto-finalized.", outcome.SubmissionId), outcome);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync();
            _context.ChangeTracker.Clear();
            var existingSubId = await _context.QuizAttempts
                .AsNoTracking()
                .Where(qa => qa.Id == attemptId)
                .Select(qa => qa.QuizSubmissionId)
                .FirstOrDefaultAsync();
            return (CurriculumOperationResult.Conflict("Quiz attempt already finalized.", existingSubId), null);
        }
        catch (DbUpdateException ex) when (IsSqlUniqueConstraintViolation(ex))
        {
            await transaction.RollbackAsync();
            _context.ChangeTracker.Clear();
            var existingSubId = await _context.QuizAttempts
                .AsNoTracking()
                .Where(qa => qa.Id == attemptId)
                .Select(qa => qa.QuizSubmissionId)
                .FirstOrDefaultAsync();
            return (CurriculumOperationResult.Conflict("Quiz attempt already finalized.", existingSubId), null);
        }
    }

    private async Task<StudentQuizResultViewModel?> FinalizeAttemptInCurrentTransactionAsync(
        int courseId,
        int courseItemId,
        string quizTitle,
        string courseCode,
        string courseTitle,
        Quiz quiz,
        string studentId,
        QuizAttempt attempt,
        Dictionary<int, int> selectedOptions,
        bool isAutoFinalized,
        DateTime nowUtc,
        int existingAttemptsCount,
        int effectiveMaxAttempts,
        Dictionary<int, string>? essayAnswers = null)
    {
        var targetStatus = isAutoFinalized ? QuizAttemptStatus.Expired : QuizAttemptStatus.Submitted;

        // Claim the active QuizAttempt row FIRST via atomic UPDATE to serialize concurrent submissions
        // and prevent SQL Server lock-order deadlocks.
        if (attempt.Id > 0)
        {
            int claimedRows = await _context.QuizAttempts
                .Where(qa => qa.Id == attempt.Id && qa.Status == QuizAttemptStatus.InProgress)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(qa => qa.Status, targetStatus)
                    .SetProperty(qa => qa.FinalizedAtUtc, nowUtc));

            if (claimedRows == 0)
            {
                return null;
            }
        }

        bool areAttemptsExhausted = (existingAttemptsCount + 1) >= effectiveMaxAttempts;
        var questions = quiz.Questions.OrderBy(q => q.Order).ToList();
        bool hasEssayQuestions = questions.Any(q => q.Type == QuestionType.Essay);

        double totalPoints = questions.Sum(q => q.Points > 0 ? q.Points : 1.0);
        double earnedPoints = 0.0;
        int correctCount = 0;

        var questionBreakdown = new List<StudentQuestionResultItemViewModel>();
        var answersToInsert = new List<QuizSubmissionAnswer>();

        foreach (var q in questions)
        {
            double qPoints = q.Points > 0 ? q.Points : 1.0;

            if (q.Type == QuestionType.Essay)
            {
                string? rawEssayText = essayAnswers != null && essayAnswers.TryGetValue(q.Id, out var essayVal) ? essayVal : null;
                string? normalizedEssayText = NormalizeEssayAnswerText(rawEssayText);

                questionBreakdown.Add(new StudentQuestionResultItemViewModel
                {
                    QuestionId = q.Id,
                    Text = q.Text,
                    Type = q.Type,
                    Points = qPoints,
                    EarnedPoints = 0.0,
                    IsCorrect = false,
                    IsPendingManualGrade = true,
                    StudentAnswerText = normalizedEssayText,
                    SelectedOptionId = null,
                    SelectedOptionText = normalizedEssayText ?? "No answer provided",
                    Options = new List<StudentOptionResultItemViewModel>()
                });

                answersToInsert.Add(new QuizSubmissionAnswer
                {
                    QuestionId = q.Id,
                    SelectedOptionId = null,
                    AnswerText = normalizedEssayText,
                    PointsEarned = 0.0,
                    IsCorrect = null,
                    CreatedAt = nowUtc
                });
                continue;
            }

            int? selectedOptId = null;
            if (selectedOptions.TryGetValue(q.Id, out int optId))
            {
                selectedOptId = optId;
            }

            var selectedOpt = selectedOptId.HasValue ? q.Options.FirstOrDefault(o => o.Id == selectedOptId.Value) : null;
            if (selectedOpt == null)
            {
                selectedOptId = null;
            }
            bool isQuestionCorrect = selectedOpt != null && selectedOpt.IsCorrect;

            if (isQuestionCorrect)
            {
                earnedPoints += qPoints;
                correctCount++;
            }

            questionBreakdown.Add(new StudentQuestionResultItemViewModel
            {
                QuestionId = q.Id,
                Text = q.Text,
                Type = q.Type,
                Points = qPoints,
                EarnedPoints = isQuestionCorrect ? qPoints : 0.0,
                IsCorrect = isQuestionCorrect,
                IsPendingManualGrade = false,
                SelectedOptionId = selectedOptId,
                SelectedOptionText = selectedOpt?.Text ?? "No answer provided",
                Options = q.Options.Select(o => new StudentOptionResultItemViewModel
                {
                    OptionId = o.Id,
                    Text = o.Text,
                    IsCorrect = areAttemptsExhausted ? o.IsCorrect : false,
                    IsSelected = selectedOptId.HasValue && selectedOptId.Value == o.Id
                }).ToList()
            });

            answersToInsert.Add(new QuizSubmissionAnswer
            {
                QuestionId = q.Id,
                SelectedOptionId = selectedOptId,
                AnswerText = selectedOpt?.Text,
                PointsEarned = isQuestionCorrect ? qPoints : 0.0,
                IsCorrect = isQuestionCorrect,
                CreatedAt = nowUtc
            });
        }

        double score = totalPoints > 0 ? Math.Round((earnedPoints / totalPoints) * 100.0, 2) : 0.0;
        bool isPassed = !hasEssayQuestions && totalPoints > 0 && score >= 50.0;

        DateTime? attemptDeadlineUtc = EnsureUtcKind(attempt.DeadlineUtc);
        DateTime recordedSubmittedAt = isAutoFinalized && attemptDeadlineUtc.HasValue && nowUtc > attemptDeadlineUtc.Value
            ? attemptDeadlineUtc.Value
            : nowUtc;

        var submission = new QuizSubmission
        {
            QuizId = quiz.Id,
            StudentId = studentId,
            Score = score,
            IsPassed = isPassed,
            MaxAttemptsAllowed = effectiveMaxAttempts,
            StartedAtUtc = EnsureUtcKind(attempt.StartedAtUtc),
            IsAutoFinalized = isAutoFinalized,
            RequiresManualGrading = hasEssayQuestions,
            IsManualGradingCompleted = !hasEssayQuestions,
            SubmittedAt = recordedSubmittedAt
        };

        _context.QuizSubmissions.Add(submission);
        if (attempt.Id == 0)
        {
            attempt.Status = targetStatus;
            attempt.FinalizedAtUtc = nowUtc;
            attempt.QuizSubmission = submission;
            _context.QuizAttempts.Add(attempt);
        }
        await _context.SaveChangesAsync();

        if (attempt.Id > 0)
        {
            await _context.QuizAttempts
                .Where(qa => qa.Id == attempt.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(qa => qa.QuizSubmissionId, submission.Id));
        }

        foreach (var ans in answersToInsert)
        {
            ans.QuizSubmissionId = submission.Id;
            ans.CreatedAt = submission.SubmittedAt;
        }
        _context.QuizSubmissionAnswers.AddRange(answersToInsert);
        await _context.SaveChangesAsync();

        var allAttemptScores = await _context.QuizSubmissions
            .AsNoTracking()
            .Where(qs => qs.QuizId == quiz.Id && qs.StudentId == studentId)
            .Select(qs => qs.Score)
            .ToListAsync();
        double bestScore = allAttemptScores.Any() ? allAttemptScores.Max() : score;

        return new StudentQuizResultViewModel
        {
            CourseId = courseId,
            CourseCode = courseCode,
            CourseTitle = courseTitle,
            CourseItemId = courseItemId,
            QuizId = quiz.Id,
            QuizTitle = quizTitle,
            PassingScore = quiz.PassingScore > 0 ? quiz.PassingScore : 50.0,
            SubmissionId = submission.Id,
            AttemptNumber = existingAttemptsCount + 1,
            MaxAttempts = effectiveMaxAttempts,
            AreAttemptsExhausted = areAttemptsExhausted,
            Score = score,
            BestScore = bestScore,
            IsPassed = isPassed,
            RequiresManualGrading = submission.RequiresManualGrading,
            IsManualGradingCompleted = submission.IsManualGradingCompleted,
            StartedAtUtc = submission.StartedAtUtc,
            IsAutoFinalized = submission.IsAutoFinalized,
            SubmittedAt = submission.SubmittedAt,
            TotalPoints = totalPoints,
            EarnedPoints = earnedPoints,
            TotalQuestions = questions.Count,
            CorrectQuestionsCount = correctCount,
            Questions = questionBreakdown
        };
    }

    private async Task TryDispatchQuizNotificationAsync(
        string studentId,
        int courseId,
        int courseItemId,
        string quizTitle,
        double score,
        bool isPassed,
        bool requiresManualGrading = false)
    {
        try
        {
            var notif = new Notification
            {
                UserId = studentId,
                Type = NotificationType.GradeReleased,
                Title = requiresManualGrading ? $"Quiz Submitted (Pending Review): {quizTitle}" : $"Quiz Graded: {quizTitle}",
                Message = requiresManualGrading
                    ? $"Your quiz submission for {quizTitle} has been received and is awaiting manual essay grading."
                    : $"Your score for {quizTitle} is {score}% ({(isPassed ? "Passed" : "Not Passed")}).",
                TargetUrl = $"/Student/Course/{courseId}/Quiz/{courseItemId}",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };
            _context.Notifications.Add(notif);
            await _context.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to dispatch quiz grade notification for student {StudentId}.", studentId);
        }
    }

    private static bool IsSqlUniqueConstraintViolation(DbUpdateException ex)
    {
        return ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);
    }

    public async Task<StudentQuizResultViewModel?> GetStudentQuizResultAsync(int courseId, int courseItemId, int submissionId, string studentId, bool allowAdminPreview = false)
    {
        if (courseId <= 0 || courseItemId <= 0 || submissionId <= 0 || string.IsNullOrWhiteSpace(studentId)) return null;

        var submission = await _context.QuizSubmissions
            .AsNoTracking()
            .Include(qs => qs.GradedBy)
            .Include(qs => qs.Quiz)
                .ThenInclude(q => q.CourseItem)
                    .ThenInclude(ci => ci.Chapter)
                        .ThenInclude(ch => ch.Course)
            .Include(qs => qs.Quiz)
                .ThenInclude(q => q.Questions)
                    .ThenInclude(qu => qu.Options)
            .Include(qs => qs.Answers)
                .ThenInclude(a => a.SelectedOption)
            .FirstOrDefaultAsync(qs => qs.Id == submissionId);

        if (submission == null) return null;

        // Student isolation check: student can only view their own submission (Admin preview may inspect any)
        if (!allowAdminPreview && submission.StudentId != studentId)
        if (submission.StudentId != studentId)
        {
            _logger.LogWarning("GetStudentQuizResultAsync: Student {StudentId} attempted to access submission {SubmissionId} belonging to {OwnerId}.",
                studentId, submissionId, submission.StudentId);
            return null;
        }

        // Cross-course check
        if (submission.Quiz.CourseItemId != courseItemId || submission.Quiz.CourseItem.Chapter.CourseId != courseId)
        {
            _logger.LogWarning("GetStudentQuizResultAsync: Submission {SubmissionId} does not belong to Course {CourseId} / CourseItem {CourseItemId}.",
                submissionId, courseId, courseItemId);
            return null;
        }

        var quiz = submission.Quiz;
        var courseItem = quiz.CourseItem;
        var questions = quiz.Questions.OrderBy(q => q.Order).ToList();
        double totalPoints = questions.Sum(q => q.Points > 0 ? q.Points : 1.0);

        // Load all attempts for attempt number and highest score
        var allStudentAttempts = await _context.QuizSubmissions
            .AsNoTracking()
            .Where(qs => qs.QuizId == quiz.Id && qs.StudentId == submission.StudentId)
            .OrderBy(qs => qs.SubmittedAt)
            .ToListAsync();

        int attemptIndex = allStudentAttempts.FindIndex(s => s.Id == submissionId);
        int attemptNumber = attemptIndex >= 0 ? attemptIndex + 1 : 1;
        var firstAttempt = allStudentAttempts.FirstOrDefault();
        int effectiveMaxAttempts = firstAttempt != null && firstAttempt.MaxAttemptsAllowed > 0
            ? firstAttempt.MaxAttemptsAllowed
            : (quiz.MaxAttempts > 0 ? quiz.MaxAttempts : 3);
        double bestScore = allStudentAttempts.Any() ? allStudentAttempts.Max(s => s.Score) : submission.Score;
        bool canRetake = allStudentAttempts.Count < effectiveMaxAttempts;
        bool areAttemptsExhausted = allStudentAttempts.Count >= effectiveMaxAttempts;

        var answersMap = submission.Answers.ToDictionary(a => a.QuestionId);
        int correctCount = submission.Answers.Count(a => a.IsCorrect == true);
        double earnedPoints = submission.Answers.Any() ? submission.Answers.Sum(a => a.PointsEarned) : Math.Round((submission.Score / 100.0) * totalPoints, 2);

        var questionBreakdown = questions.Select(q =>
        {
            answersMap.TryGetValue(q.Id, out var savedAnswer);
            int? selectedOptId = savedAnswer?.SelectedOptionId;
            string selectedText = q.Type == QuestionType.Essay
                ? (savedAnswer?.AnswerText ?? "No answer provided")
                : (savedAnswer?.SelectedOption?.Text ?? savedAnswer?.AnswerText ?? "No answer provided");
            bool isPendingManualGrade = q.Type == QuestionType.Essay && savedAnswer?.IsCorrect == null;
            bool isCorrect = savedAnswer?.IsCorrect ?? false;
            double qEarnedPoints = savedAnswer?.PointsEarned ?? 0.0;

            return new StudentQuestionResultItemViewModel
            {
                QuestionId = q.Id,
                Text = q.Text,
                Type = q.Type,
                Points = q.Points,
                EarnedPoints = qEarnedPoints,
                IsCorrect = isCorrect,
                IsPendingManualGrade = isPendingManualGrade,
                StudentAnswerText = q.Type == QuestionType.Essay ? savedAnswer?.AnswerText : null,
                GraderFeedback = savedAnswer?.Feedback,
                SelectedOptionId = selectedOptId,
                SelectedOptionText = selectedText,
                Options = q.Options.Select(o => new StudentOptionResultItemViewModel
                {
                    OptionId = o.Id,
                    Text = o.Text,
                    IsCorrect = areAttemptsExhausted ? o.IsCorrect : false,
                    IsSelected = selectedOptId.HasValue && selectedOptId.Value == o.Id
                }).ToList()
            };
        }).ToList();

        return new StudentQuizResultViewModel
        {
            CourseId = courseId,
            CourseCode = courseItem.Chapter.Course?.Code ?? "",
            CourseTitle = courseItem.Chapter.Course?.Title ?? "",
            CourseItemId = courseItemId,
            QuizId = quiz.Id,
            QuizTitle = courseItem.Title,
            PassingScore = quiz.PassingScore > 0 ? quiz.PassingScore : 50.0,
            SubmissionId = submission.Id,
            AttemptNumber = attemptNumber,
            MaxAttempts = effectiveMaxAttempts,
            AreAttemptsExhausted = areAttemptsExhausted,
            Score = submission.Score,
            BestScore = bestScore,
            IsPassed = submission.IsPassed,
            RequiresManualGrading = submission.RequiresManualGrading,
            IsManualGradingCompleted = submission.IsManualGradingCompleted,
            GradedAt = submission.GradedAt,
            GradedByName = submission.GradedBy?.FullName ?? submission.GradedBy?.UserName,
            StartedAtUtc = submission.StartedAtUtc,
            IsAutoFinalized = submission.IsAutoFinalized,
            SubmittedAt = submission.SubmittedAt,
            TotalPoints = totalPoints,
            EarnedPoints = earnedPoints,
            TotalQuestions = questions.Count,
            CorrectQuestionsCount = correctCount,
            Questions = questionBreakdown
        };
    }

}
