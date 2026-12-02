using Microsoft.EntityFrameworkCore;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Services.Implementations;

public class CurriculumAuthoringService : ICurriculumAuthoringService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<CurriculumAuthoringService> _logger;
    private readonly IHtmlSanitizationService _htmlSanitizer;

    public CurriculumAuthoringService(
        ApplicationDbContext context,
        ILogger<CurriculumAuthoringService> logger,
        IHtmlSanitizationService? htmlSanitizer = null)
    {
        _context = context;
        _logger = logger;
        _htmlSanitizer = htmlSanitizer ?? new HtmlSanitizationService();
    }

    internal static async Task<int> ComputeNextItemPositionAsync(ApplicationDbContext context, int chapterId)
    {
        var maxPos = await context.CourseItems
            .Where(ci => ci.ChapterId == chapterId)
            .MaxAsync(ci => (int?)ci.Position) ?? 0;

        return maxPos + 1;
    }
    public async Task<CourseCurriculumViewModel?> GetCurriculumAsync(int courseId)
    {
        if (courseId <= 0) return null;

        var course = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Major)
            .Include(c => c.Semester)
            .Include(c => c.Teacher)
            .Include(c => c.Chapters.OrderBy(ch => ch.Position))
                .ThenInclude(ch => ch.CourseItems.OrderBy(ci => ci.Position))
                    .ThenInclude(ci => ci.Lesson)
            .Include(c => c.Chapters.OrderBy(ch => ch.Position))
                .ThenInclude(ch => ch.CourseItems.OrderBy(ci => ci.Position))
                    .ThenInclude(ci => ci.Book)
            .Include(c => c.Chapters.OrderBy(ch => ch.Position))
                .ThenInclude(ch => ch.CourseItems.OrderBy(ci => ci.Position))
                    .ThenInclude(ci => ci.Assignment)
            .Include(c => c.Chapters.OrderBy(ch => ch.Position))
                .ThenInclude(ch => ch.CourseItems.OrderBy(ci => ci.Position))
                    .ThenInclude(ci => ci.Quiz)
                        .ThenInclude(q => q!.Questions)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == courseId);

        if (course == null)
        {
            _logger.LogWarning("GetCurriculumAsync: Course ID {CourseId} not found.", courseId);
            return null;
        }

        var allCoursePrereqs = await _context.CourseItemPrerequisites
            .Where(p => p.CourseItem.Chapter.CourseId == courseId)
            .Include(p => p.RequiredCourseItem)
            .AsNoTracking()
            .ToListAsync();

        var prereqMap = allCoursePrereqs
            .GroupBy(p => p.CourseItemId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var viewModel = new CourseCurriculumViewModel
        {
            CourseId = course.Id,
            CourseCode = course.Code,
            CourseTitle = course.Title,
            CourseDescription = course.Description,
            Thumbnail = course.Thumbnail,
            Status = course.Status,
            AccessMode = course.AccessMode,
            MajorName = course.Major?.Name,
            MajorCode = course.Major?.Code,
            SemesterName = course.Semester?.Name,
            TeacherName = course.Teacher?.FullName,
            Modules = course.Chapters
                .OrderBy(ch => ch.Position)
                .Select(ch => new CurriculumModuleViewModel
                {
                    Id = ch.Id,
                    CourseId = ch.CourseId,
                    Title = ch.Title,
                    Position = ch.Position,
                    Items = ch.CourseItems
                        .Where(ci => ci.ChapterId == ch.Id)
                        .OrderBy(ci => ci.Position)
                        .Select(ci => new CurriculumItemViewModel
                        {
                            Id = ci.Id,
                            ChapterId = ci.ChapterId,
                            Title = ci.Title,
                            Position = ci.Position,
                            Type = ci.Type,
                            LessonId = ci.Lesson?.Id,
                            VideoUrl = VideoStorageService.NormalizeInternalVideoUrl(ci.Lesson?.VideoUrl),
                            ContentHtml = ci.Lesson?.ContentHtml,
                            BookId = ci.Book?.Id,
                            FileUrl = BookStorageService.NormalizeInternalBookPdfUrl(ci.Book?.FileUrl),
                            FileType = ci.Book != null ? "PDF" : null,
                            FileSize = ci.Book?.FileSize,
                            AssignmentId = ci.Assignment?.Id,
                            Instruction = ci.Assignment?.Instruction,
                            MaxScore = ci.Assignment?.MaxScore,
                            DueDate = ci.Assignment?.DueDate,
                            QuizId = ci.Quiz?.Id,
                            TimeLimitMinutes = ci.Quiz?.TimeLimitMinutes,
                            PassingScore = ci.Quiz?.PassingScore,
                            MaxAttempts = ci.Quiz?.MaxAttempts,
                            IsPublished = ci.Quiz?.IsPublished ?? false,
                            QuestionCount = ci.Quiz?.Questions?.Count ?? 0,
                            PrerequisiteItemIds = prereqMap.TryGetValue(ci.Id, out var pList) ? pList.Select(p => p.RequiredCourseItemId).ToList() : new(),
                            PrerequisiteItemTitles = prereqMap.TryGetValue(ci.Id, out var pList2) ? pList2.Select(p => p.RequiredCourseItem?.Title ?? $"Item #{p.RequiredCourseItemId}").ToList() : new()
                        })
                        .ToList()
                })
                .ToList(),
            ModuleCreateModel = new ModuleCreateViewModel { CourseId = course.Id },
            LessonCreateModel = new LessonCreateViewModel { CourseId = course.Id },
            BookCreateModel = new BookCreateViewModel { CourseId = course.Id },
            AssignmentCreateModel = new AssignmentCreateViewModel { CourseId = course.Id },
            QuizCreateModel = new QuizCreateViewModel { CourseId = course.Id }
        };

        return viewModel;
    }

    public async Task<IEnumerable<Chapter>> GetChaptersByCourseIdAsync(int courseId)
    {
        if (courseId <= 0) return Enumerable.Empty<Chapter>();

        return await _context.Chapters
            .AsNoTracking()
            .Where(ch => ch.CourseId == courseId)
            .OrderBy(ch => ch.Position)
            .ToListAsync();
    }

    public async Task<List<CurriculumModuleViewModel>> GetModulesByCourseIdAsync(int courseId)
    {
        if (courseId <= 0) return new List<CurriculumModuleViewModel>();

        return await _context.Chapters
            .AsNoTracking()
            .Where(ch => ch.CourseId == courseId)
            .OrderBy(ch => ch.Position)
            .Select(ch => new CurriculumModuleViewModel
            {
                Id = ch.Id,
                CourseId = ch.CourseId,
                Title = ch.Title,
                Position = ch.Position,
                Items = ch.CourseItems
                    .Where(ci => ci.ChapterId == ch.Id)
                    .OrderBy(ci => ci.Position)
                    .Select(ci => new CurriculumItemViewModel
                    {
                        Id = ci.Id,
                        ChapterId = ci.ChapterId,
                        Title = ci.Title,
                        Position = ci.Position,
                        Type = ci.Type,
                        LessonId = ci.Lesson != null ? ci.Lesson.Id : null,
                        VideoUrl = ci.Lesson != null && ci.Lesson.VideoUrl != null && ci.Lesson.VideoUrl.StartsWith("/Student/Video/") ? ci.Lesson.VideoUrl : null,
                        ContentHtml = ci.Lesson != null ? ci.Lesson.ContentHtml : null
                    })
                    .ToList()
            })
            .ToListAsync();
    }

    public async Task<Chapter?> GetChapterByIdAsync(int chapterId)
    {
        if (chapterId <= 0) return null;
        return await _context.Chapters.AsNoTracking().FirstOrDefaultAsync(ch => ch.Id == chapterId);
    }

    public async Task<CurriculumOperationResult> CreateChapterAsync(int courseId, string title, int? position = null)
    {
        if (courseId <= 0)
        {
            return CurriculumOperationResult.ValidationError("A valid course ID is required.");
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return CurriculumOperationResult.ValidationError("Module title is required.");
        }

        var courseExists = await _context.Courses.AnyAsync(c => c.Id == courseId);
        if (!courseExists)
        {
            return CurriculumOperationResult.NotFound($"Course with ID {courseId} does not exist.");
        }

        int assignedPosition = position.HasValue && position.Value > 0
            ? position.Value
            : await GetNextChapterPositionAsync(courseId);

        var chapter = new Chapter
        {
            CourseId = courseId,
            Title = title.Trim(),
            Position = assignedPosition,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        try
        {
            _context.Chapters.Add(chapter);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Module '{Title}' created with ID {ChapterId} under Course {CourseId}.", chapter.Title, chapter.Id, courseId);
            return CurriculumOperationResult.Success(chapter.Id, chapter.Title, "Module created successfully.", courseId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create module '{Title}' for Course {CourseId}.", title, courseId);
            return CurriculumOperationResult.Failed("An unexpected database error occurred while creating the module.");
        }
    }

    public Task<CurriculumOperationResult> CreateChapterAsync(ModuleCreateViewModel model)
    {
        if (model == null) return Task.FromResult(CurriculumOperationResult.ValidationError("Module creation payload is required."));
        return CreateChapterAsync(model.CourseId, model.Title, model.Position);
    }

    public async Task<CurriculumOperationResult> UpdateChapterAsync(int chapterId, string title, int position, int? expectedCourseId = null)
    {
        if (chapterId <= 0)
        {
            return CurriculumOperationResult.ValidationError("Invalid module ID.");
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return CurriculumOperationResult.ValidationError("Module title is required.");
        }

        var chapter = await _context.Chapters.FindAsync(chapterId);
        if (chapter == null)
        {
            return CurriculumOperationResult.NotFound("Module not found.");
        }

        // Ownership validation: verify chapter belongs to expectedCourseId if specified
        if (expectedCourseId.HasValue && chapter.CourseId != expectedCourseId.Value)
        {
            _logger.LogWarning("Module ownership mismatch: Module {ChapterId} (Course {Actual}) does not belong to expected Course {Expected}.",
                chapterId, chapter.CourseId, expectedCourseId.Value);
            return CurriculumOperationResult.ValidationError($"Module ID {chapterId} does not belong to Course ID {expectedCourseId.Value}.");
        }

        chapter.Title = title.Trim();
        if (position > 0)
        {
            chapter.Position = position;
        }
        chapter.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _context.SaveChangesAsync();
            _logger.LogInformation("Module ID {ChapterId} updated successfully.", chapter.Id);
            return CurriculumOperationResult.Success(chapter.Id, chapter.Title, "Module updated successfully.", chapter.CourseId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update module ID {ChapterId}.", chapterId);
            return CurriculumOperationResult.Failed("An unexpected error occurred while updating the module.");
        }
    }

    public Task<CurriculumOperationResult> UpdateChapterAsync(ModuleEditViewModel model)
    {
        if (model == null) return Task.FromResult(CurriculumOperationResult.ValidationError("Module update payload is required."));
        return UpdateChapterAsync(model.Id, model.Title, model.Position, model.CourseId > 0 ? model.CourseId : null);
    }

    public async Task<CurriculumOperationResult> DeleteChapterAsync(int chapterId, int? expectedCourseId = null)
    {
        if (chapterId <= 0)
        {
            return CurriculumOperationResult.ValidationError("Invalid module ID.");
        }

        var chapter = await _context.Chapters
            .Include(ch => ch.CourseItems)
            .FirstOrDefaultAsync(ch => ch.Id == chapterId);

        if (chapter == null)
        {
            return CurriculumOperationResult.NotFound("Module not found.");
        }

        // Ownership validation: verify chapter belongs to expectedCourseId if specified
        if (expectedCourseId.HasValue && chapter.CourseId != expectedCourseId.Value)
        {
            _logger.LogWarning("Module delete ownership mismatch: Module {ChapterId} (Course {Actual}) does not belong to expected Course {Expected}.",
                chapterId, chapter.CourseId, expectedCourseId.Value);
            return CurriculumOperationResult.ValidationError($"Module ID {chapterId} does not belong to Course ID {expectedCourseId.Value}.");
        }

        // Check for student learning activity before safe cascade deletion
        var progressCount = await _context.CourseProgresses
            .CountAsync(cp => cp.CourseItem.ChapterId == chapterId);

        var quizSubCount = await _context.QuizSubmissions
            .CountAsync(qs => qs.Quiz.CourseItem.ChapterId == chapterId);

        var quizAttemptCount = await _context.QuizAttempts
            .CountAsync(qa => qa.Quiz.CourseItem.ChapterId == chapterId);

        var assignmentSubCount = await _context.AssignmentSubmissions
            .CountAsync(asub => asub.Assignment.CourseItem.ChapterId == chapterId);

        int totalQuizRecords = Math.Max(quizSubCount, quizAttemptCount);
        int totalStudentData = progressCount + totalQuizRecords + assignmentSubCount;
        if (totalStudentData > 0)
        {
            var warning = $"Cannot delete module '{chapter.Title}' because it contains active student learning records ({progressCount} progress records, {totalQuizRecords + assignmentSubCount} submissions).";
            _logger.LogWarning("Safe delete blocked for module ID {ChapterId}: {Warning}", chapterId, warning);
            return CurriculumOperationResult.BlockedByStudentData(
                chapter.Id,
                chapter.Title,
                warning,
                progressCount,
                totalQuizRecords + assignmentSubCount);
        }

        try
        {
            _context.Chapters.Remove(chapter);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Module ID {ChapterId} ('{Title}') and its syllabus items were safely deleted.", chapterId, chapter.Title);
            return CurriculumOperationResult.Success(chapterId, chapter.Title, "Module deleted successfully.", chapter.CourseId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete module ID {ChapterId}.", chapterId);
            return CurriculumOperationResult.Failed("An unexpected database error occurred while deleting the module.");
        }
    }

    public async Task<IEnumerable<CurriculumItemViewModel>?> GetLessonsByChapterIdAsync(int chapterId)
    {
        if (chapterId <= 0) return null;

        var chapterExists = await _context.Chapters.AnyAsync(ch => ch.Id == chapterId);
        if (!chapterExists)
        {
            _logger.LogWarning("GetLessonsByChapterIdAsync: Module ID {ChapterId} does not exist.", chapterId);
            return null;
        }

        return await _context.CourseItems
            .AsNoTracking()
            .Where(ci => ci.ChapterId == chapterId && ci.Type == ItemType.Lesson)
            .OrderBy(ci => ci.Position)
            .Select(ci => new CurriculumItemViewModel
            {
                Id = ci.Id,
                ChapterId = ci.ChapterId,
                Title = ci.Title,
                Position = ci.Position,
                Type = ci.Type,
                LessonId = ci.Lesson != null ? ci.Lesson.Id : (int?)null,
                VideoUrl = ci.Lesson != null && ci.Lesson.VideoUrl != null && ci.Lesson.VideoUrl.StartsWith("/Student/Video/") ? ci.Lesson.VideoUrl : null,
                ContentHtml = ci.Lesson != null ? ci.Lesson.ContentHtml : null
            })
            .ToListAsync();
    }

    public Task<IEnumerable<CurriculumItemViewModel>?> GetLessonsByModuleAsync(int moduleId) =>
        GetLessonsByChapterIdAsync(moduleId);

    // Get Lesson
    public async Task<LessonEditViewModel?> GetLessonAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null)
    {
        if (courseItemId <= 0) return null;

        var item = await _context.CourseItems
            .Include(ci => ci.Lesson)
            .Include(ci => ci.Chapter)
            .AsNoTracking()
            .FirstOrDefaultAsync(ci => (ci.Id == courseItemId || (ci.Lesson != null && ci.Lesson.Id == courseItemId)) && ci.Type == ItemType.Lesson);

        if (item == null) return null;

        if (expectedChapterId.HasValue && item.ChapterId != expectedChapterId.Value)
        {
            _logger.LogWarning("GetLessonAsync ownership mismatch: CourseItemId {CourseItemId} belongs to Chapter {ActualChapterId}, expected {ExpectedChapterId}.",
                item.Id, item.ChapterId, expectedChapterId.Value);
            return null;
        }

        if (expectedCourseId.HasValue && item.Chapter?.CourseId != expectedCourseId.Value)
        {
            _logger.LogWarning("GetLessonAsync ownership mismatch: CourseItemId {CourseItemId} belongs to Course {ActualCourseId}, expected {ExpectedCourseId}.",
                item.Id, item.Chapter?.CourseId, expectedCourseId.Value);
            return null;
        }

        var prereqs = await _context.CourseItemPrerequisites
            .Where(p => p.CourseItemId == item.Id)
            .Select(p => p.RequiredCourseItemId)
            .ToListAsync();

        return new LessonEditViewModel
        {
            CourseItemId = item.Id,
            LessonId = item.Lesson?.Id ?? 0,
            ChapterId = item.ChapterId,
            CourseId = item.Chapter?.CourseId ?? 0,
            Title = item.Title,
            Position = item.Position,
            VideoUrl = VideoStorageService.NormalizeInternalVideoUrl(item.Lesson?.VideoUrl),
            ContentHtml = item.Lesson?.ContentHtml,
            PrerequisiteItemIds = prereqs
        };
    }

    public Task<LessonEditViewModel?> GetLessonByIdAsync(int lessonId, int? expectedChapterId = null, int? expectedCourseId = null) =>
        GetLessonAsync(lessonId, expectedChapterId, expectedCourseId);

    public async Task<CurriculumOperationResult> CreateLessonAsync(
        int chapterId,
        string title,
        string? contentHtml,
        string? videoUrl,
        int? position = null,
        int? expectedCourseId = null)
    {
        if (chapterId <= 0)
        {
            return CurriculumOperationResult.ValidationError("Parent module selection is required.");
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return CurriculumOperationResult.ValidationError("Lesson title is required.");
        }

        var chapter = await _context.Chapters.FindAsync(chapterId);
        if (chapter == null)
        {
            return CurriculumOperationResult.NotFound("Parent module does not exist.");
        }

        if (expectedCourseId.HasValue && chapter.CourseId != expectedCourseId.Value)
        {
            return CurriculumOperationResult.ValidationError("Parent module does not belong to the specified course.");
        }

        string? sanitizedVideoUrl = null;
        if (!string.IsNullOrWhiteSpace(videoUrl))
        {
            sanitizedVideoUrl = VideoStorageService.NormalizeInternalVideoUrl(videoUrl);
            if (sanitizedVideoUrl == null)
            {
                return CurriculumOperationResult.ValidationError("External video URLs are not supported. Please upload a local MP4, WebM, or OGG video file.");
            }
        }

        var sanitizedContentHtml = _htmlSanitizer.SanitizeLessonHtml(contentHtml);

        int assignedPosition = position.HasValue && position.Value > 0
            ? position.Value
            : await GetNextItemPositionAsync(chapterId);

        using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            // 1. Create generic container CourseItem
            var courseItem = new CourseItem
            {
                ChapterId = chapterId,
                Title = title.Trim(),
                Position = assignedPosition,
                Type = ItemType.Lesson
            };
            _context.CourseItems.Add(courseItem);
            await _context.SaveChangesAsync();

            // 2. Create 1:1 child Lesson entity
            var lesson = new Lesson
            {
                CourseItemId = courseItem.Id,
                ContentHtml = sanitizedContentHtml,
                VideoUrl = sanitizedVideoUrl
            };
            _context.Lessons.Add(lesson);
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            _logger.LogInformation("Lesson '{Title}' created with CourseItemID {CourseItemId} and LessonID {LessonId}.",
                courseItem.Title, courseItem.Id, lesson.Id);

            // Notify enrolled students of the new lesson
            try
            {
                var enrolledStudentIds = await _context.Enrollments
                    .Where(e => e.CourseId == chapter.CourseId)
                    .Select(e => e.StudentId)
                    .ToListAsync();

                if (enrolledStudentIds.Any())
                {
                    var now = DateTime.UtcNow;
                    var notifs = enrolledStudentIds.Select(sid => new Notification
                    {
                        UserId = sid,
                        Type = NotificationType.NewLesson,
                        Title = $"New Lesson: {courseItem.Title}",
                        Message = $"A new lesson has been added to {chapter.Course?.Title ?? "your course"}.",
                        TargetUrl = $"/Student/Course/{chapter.CourseId}/Lesson/{courseItem.Id}",
                        IsRead = false,
                        CreatedAt = now
                    });
                    _context.Notifications.AddRange(notifs);
                    await _context.SaveChangesAsync();
                }
            }
            catch (Exception notifEx)
            {
                _logger.LogWarning(notifEx, "Failed to dispatch new lesson notifications for CourseItem {CourseItemId}.", courseItem.Id);
            }

            return CurriculumOperationResult.Success(courseItem.Id, courseItem.Title, "Lesson created successfully.", chapterId, lesson.Id);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            _logger.LogError(ex, "Failed to create lesson '{Title}' under Chapter {ChapterId}.", title, chapterId);
            return CurriculumOperationResult.Failed("An unexpected database error occurred while creating the lesson.");
        }
    }

    public async Task<CurriculumOperationResult> CreateLessonAsync(LessonCreateViewModel model)
    {
        if (model == null) return CurriculumOperationResult.ValidationError("Lesson creation payload is required.");
        var result = await CreateLessonAsync(
            model.ChapterId,
            model.Title,
            model.ContentHtml,
            model.VideoUrl,
            model.Position,
            model.CourseId > 0 ? model.CourseId : null);

        if (result.IsSuccess && result.EntityId.HasValue && model.PrerequisiteItemIds != null && model.PrerequisiteItemIds.Any())
        {
            var chapter = await _context.Chapters.AsNoTracking().FirstOrDefaultAsync(ch => ch.Id == model.ChapterId);
            if (chapter != null)
            {
                await SetItemPrerequisitesInternalAsync(result.EntityId.Value, model.PrerequisiteItemIds, chapter.CourseId);
            }
        }

        return result;
    }

    public async Task<CurriculumOperationResult> UpdateLessonAsync(
        int courseItemId,
        string title,
        string? contentHtml,
        string? videoUrl,
        int position,
        int? expectedChapterId = null,
        int? expectedCourseId = null)
    {
        if (courseItemId <= 0)
        {
            return CurriculumOperationResult.ValidationError("Invalid course item ID.");
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return CurriculumOperationResult.ValidationError("Lesson title is required.");
        }

        var courseItem = await _context.CourseItems
            .Include(ci => ci.Lesson)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => (ci.Id == courseItemId || (ci.Lesson != null && ci.Lesson.Id == courseItemId)) && ci.Type == ItemType.Lesson);

        if (courseItem == null)
        {
            return CurriculumOperationResult.NotFound("Lesson not found.");
        }

        // Validate Module ownership
        if (expectedChapterId.HasValue && courseItem.ChapterId != expectedChapterId.Value)
        {
            var msg = "Ownership mismatch: This lesson does not belong to the specified module.";
            _logger.LogWarning("UpdateLessonAsync: {Message} CourseItemId={CourseItemId}, Actual={Actual}, Expected={Expected}",
                msg, courseItem.Id, courseItem.ChapterId, expectedChapterId.Value);
            return CurriculumOperationResult.ValidationError(msg);
        }

        // Validate Course ownership
        if (expectedCourseId.HasValue && courseItem.Chapter?.CourseId != expectedCourseId.Value)
        {
            var msg = "Ownership mismatch: This lesson does not belong to the specified course.";
            _logger.LogWarning("UpdateLessonAsync: {Message} CourseItemId={CourseItemId}, Actual={Actual}, Expected={Expected}",
                msg, courseItem.Id, courseItem.Chapter?.CourseId, expectedCourseId.Value);
            return CurriculumOperationResult.ValidationError(msg);
        }

        string? sanitizedVideoUrl = null;
        if (!string.IsNullOrWhiteSpace(videoUrl))
        {
            sanitizedVideoUrl = VideoStorageService.NormalizeInternalVideoUrl(videoUrl);
            if (sanitizedVideoUrl == null)
            {
                return CurriculumOperationResult.ValidationError("External video URLs are not supported. Please upload a local MP4, WebM, or OGG video file.");
            }
        }

        var sanitizedContentHtml = _htmlSanitizer.SanitizeLessonHtml(contentHtml);

        courseItem.Title = title.Trim();
        if (position > 0)
        {
            courseItem.Position = position;
        }

        if (courseItem.Lesson == null)
        {
            // Fallback recovery if 1:1 child lesson row was missing
            courseItem.Lesson = new Lesson
            {
                CourseItemId = courseItem.Id,
                ContentHtml = sanitizedContentHtml,
                VideoUrl = sanitizedVideoUrl
            };
            _context.Lessons.Add(courseItem.Lesson);
        }
        else
        {
            courseItem.Lesson.ContentHtml = sanitizedContentHtml;
            courseItem.Lesson.VideoUrl = sanitizedVideoUrl;
        }

        try
        {
            await _context.SaveChangesAsync();
            _logger.LogInformation("Lesson ID {CourseItemId} ('{Title}') updated successfully.", courseItem.Id, courseItem.Title);
            return CurriculumOperationResult.Success(courseItem.Id, courseItem.Title, "Lesson updated successfully.", courseItem.ChapterId, courseItem.Lesson?.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update lesson ID {CourseItemId}.", courseItem.Id);
            return CurriculumOperationResult.Failed("An unexpected database error occurred while updating the lesson.");
        }
    }

    public async Task<CurriculumOperationResult> UpdateLessonAsync(LessonEditViewModel model)
    {
        if (model == null) return CurriculumOperationResult.ValidationError("Lesson update payload is required.");
        int targetId = model.CourseItemId > 0 ? model.CourseItemId : model.LessonId;
        var result = await UpdateLessonAsync(
            targetId,
            model.Title,
            model.ContentHtml,
            model.VideoUrl,
            model.Position,
            model.ChapterId > 0 ? model.ChapterId : null,
            model.CourseId > 0 ? model.CourseId : null);

        if (result.IsSuccess && model.PrerequisiteItemIds != null)
        {
            var item = await _context.CourseItems.Include(ci => ci.Chapter).AsNoTracking().FirstOrDefaultAsync(ci => ci.Id == targetId);
            if (item != null && item.Chapter != null)
            {
                await SetItemPrerequisitesInternalAsync(targetId, model.PrerequisiteItemIds, item.Chapter.CourseId);
            }
        }

        return result;
    }

    public async Task<CurriculumOperationResult> DeleteLessonAsync(
        int courseItemId,
        int? expectedChapterId = null,
        int? expectedCourseId = null)
    {
        if (courseItemId <= 0)
        {
            return CurriculumOperationResult.ValidationError("Invalid course item ID.");
        }

        var courseItem = await _context.CourseItems
            .Include(ci => ci.Lesson)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => (ci.Id == courseItemId || (ci.Lesson != null && ci.Lesson.Id == courseItemId)) && ci.Type == ItemType.Lesson);

        if (courseItem == null)
        {
            return CurriculumOperationResult.NotFound("Lesson not found.");
        }

        // Validate Module ownership
        if (expectedChapterId.HasValue && courseItem.ChapterId != expectedChapterId.Value)
        {
            var msg = "Ownership mismatch: This lesson does not belong to the specified module.";
            _logger.LogWarning("DeleteLessonAsync: {Message} CourseItemId={CourseItemId}, Actual={Actual}, Expected={Expected}",
                msg, courseItem.Id, courseItem.ChapterId, expectedChapterId.Value);
            return CurriculumOperationResult.ValidationError(msg);
        }

        // Validate Course ownership
        if (expectedCourseId.HasValue && courseItem.Chapter?.CourseId != expectedCourseId.Value)
        {
            var msg = "Ownership mismatch: This lesson does not belong to the specified course.";
            _logger.LogWarning("DeleteLessonAsync: {Message} CourseItemId={CourseItemId}, Actual={Actual}, Expected={Expected}",
                msg, courseItem.Id, courseItem.Chapter?.CourseId, expectedCourseId.Value);
            return CurriculumOperationResult.ValidationError(msg);
        }

        var progressCount = await _context.CourseProgresses
            .CountAsync(cp => cp.CourseItemId == courseItem.Id);

        if (progressCount > 0)
        {
            var warning = $"Cannot delete lesson '{courseItem.Title}' because {progressCount} student(s) have recorded progress on this item.";
            _logger.LogWarning("Safe delete blocked for lesson ID {CourseItemId}: {Warning}", courseItem.Id, warning);
            return CurriculumOperationResult.BlockedByStudentData(
                courseItem.Id,
                courseItem.Title,
                warning,
                progressCount: progressCount);
        }

        try
        {
            _context.CourseItems.Remove(courseItem);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Lesson ID {CourseItemId} ('{Title}') deleted cleanly.", courseItem.Id, courseItem.Title);
            return CurriculumOperationResult.Success(courseItem.Id, courseItem.Title, "Lesson deleted successfully.", courseItem.ChapterId, courseItem.Lesson?.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete lesson ID {CourseItemId}.", courseItem.Id);
            return CurriculumOperationResult.Failed("An unexpected database error occurred while deleting the lesson.");
        }
    }

    public async Task<int> GetNextChapterPositionAsync(int courseId)
    {
        var maxPos = await _context.Chapters
            .Where(ch => ch.CourseId == courseId)
            .MaxAsync(ch => (int?)ch.Position) ?? 0;

        return maxPos + 1;
    }

    public async Task<int> GetNextItemPositionAsync(int chapterId)
    {
        var maxPos = await _context.CourseItems
            .Where(ci => ci.ChapterId == chapterId)
            .MaxAsync(ci => (int?)ci.Position) ?? 0;

        return maxPos + 1;
    }

    // =========================================================================
    // STEP 4.3B BOOK & ASSIGNMENT MANAGEMENT (FACULTY AUTHORING)
    // =========================================================================

    public async Task<CurriculumOperationResult> CreateBookAsync(BookCreateViewModel model)
    {
        if (model == null) return CurriculumOperationResult.ValidationError("Invalid resource/book data.");
        if (string.IsNullOrWhiteSpace(model.Title)) return CurriculumOperationResult.ValidationError("Resource title is required.");
        if (model.ChapterId <= 0) return CurriculumOperationResult.ValidationError("Valid Module ID is required.");

        var safeFileUrl = BookStorageService.NormalizeInternalBookPdfUrl(model.FileUrl);
        if (safeFileUrl == null)
        {
            return CurriculumOperationResult.ValidationError("Only uploaded PDF books are supported. Please upload a PDF file from your device.");
        }

        if (!string.IsNullOrWhiteSpace(model.FileType) &&
            !string.Equals(model.FileType.Trim(), "PDF", StringComparison.OrdinalIgnoreCase))
        {
            return CurriculumOperationResult.ValidationError("Only PDF books are supported.");
        }

        var chapter = await _context.Chapters.Include(ch => ch.Course).FirstOrDefaultAsync(ch => ch.Id == model.ChapterId);
        if (chapter == null) return CurriculumOperationResult.NotFound("Module not found.");
        if (model.CourseId > 0 && chapter.CourseId != model.CourseId)
        {
            return CurriculumOperationResult.ValidationError("Module does not belong to the specified course.");
        }

        int position = model.Position ?? await GetNextItemPositionAsync(model.ChapterId);

        var courseItem = new CourseItem
        {
            Title = model.Title.Trim(),
            Position = position,
            Type = ItemType.Book,
            ChapterId = model.ChapterId
        };
        _context.CourseItems.Add(courseItem);
        await _context.SaveChangesAsync();

        var book = new Book
        {
            CourseItemId = courseItem.Id,
            FileUrl = safeFileUrl,
            FileType = "PDF",
            FileSize = model.FileSize
        };
        _context.Books.Add(book);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Book ID {BookId} created under CourseItem ID {CourseItemId} in Chapter {ChapterId}.",
            book.Id, courseItem.Id, model.ChapterId);

        return CurriculumOperationResult.Ok("Resource / Book created successfully.", courseItem.Id);
    }

    public async Task<CurriculumOperationResult> UpdateBookAsync(BookEditViewModel model)
    {
        if (model == null) return CurriculumOperationResult.ValidationError("Invalid book edit data.");
        if (string.IsNullOrWhiteSpace(model.Title)) return CurriculumOperationResult.ValidationError("Resource title is required.");
        if (model.CourseItemId <= 0) return CurriculumOperationResult.ValidationError("Valid CourseItem ID is required.");

        var safeFileUrl = BookStorageService.NormalizeInternalBookPdfUrl(model.FileUrl);
        if (safeFileUrl == null)
        {
            return CurriculumOperationResult.ValidationError("Only uploaded PDF books are supported. Please upload a PDF file from your device.");
        }

        if (!string.IsNullOrWhiteSpace(model.FileType) &&
            !string.Equals(model.FileType.Trim(), "PDF", StringComparison.OrdinalIgnoreCase))
        {
            return CurriculumOperationResult.ValidationError("Only PDF books are supported.");
        }

        var courseItem = await _context.CourseItems
            .Include(ci => ci.Book)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => ci.Id == model.CourseItemId && ci.Type == ItemType.Book);

        if (courseItem == null || courseItem.Book == null) return CurriculumOperationResult.NotFound("Resource not found.");

        if (model.CourseId > 0 && courseItem.Chapter.CourseId != model.CourseId)
        {
            return CurriculumOperationResult.ValidationError("Resource does not belong to the specified course.");
        }
        if (model.ChapterId > 0 && courseItem.ChapterId != model.ChapterId)
        {
            return CurriculumOperationResult.ValidationError("Resource does not belong to the specified module.");
        }

        courseItem.Title = model.Title.Trim();
        courseItem.Position = model.Position;
        courseItem.Book.FileUrl = safeFileUrl;
        courseItem.Book.FileType = "PDF";
        courseItem.Book.FileSize = model.FileSize;

        await _context.SaveChangesAsync();
        _logger.LogInformation("Book ID {BookId} updated successfully.", courseItem.Book.Id);
        return CurriculumOperationResult.Ok("Resource / Book updated successfully.");
    }

    public async Task<CurriculumOperationResult> DeleteBookAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null)
    {
        if (courseItemId <= 0) return CurriculumOperationResult.ValidationError("Invalid course item ID.");

        var courseItem = await _context.CourseItems
            .Include(ci => ci.Book)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Book);

        if (courseItem == null) return CurriculumOperationResult.NotFound("Resource not found.");

        if (expectedCourseId.HasValue && courseItem.Chapter.CourseId != expectedCourseId.Value)
        {
            return CurriculumOperationResult.ValidationError("Resource does not belong to the specified course.");
        }
        if (expectedChapterId.HasValue && courseItem.ChapterId != expectedChapterId.Value)
        {
            return CurriculumOperationResult.ValidationError("Resource does not belong to the specified module.");
        }

        _context.CourseItems.Remove(courseItem);
        await _context.SaveChangesAsync();
        _logger.LogInformation("Book CourseItem ID {CourseItemId} deleted successfully.", courseItemId);
        return CurriculumOperationResult.Success(courseItemId, courseItem.Title, "Resource / Book deleted successfully.", courseItem.Chapter?.CourseId);
    }

    public async Task<BookEditViewModel?> GetBookByIdAsync(int courseItemId)
    {
        if (courseItemId <= 0) return null;

        var courseItem = await _context.CourseItems
            .AsNoTracking()
            .Include(ci => ci.Book)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Book);

        if (courseItem == null || courseItem.Book == null) return null;

        return new BookEditViewModel
        {
            CourseItemId = courseItem.Id,
            BookId = courseItem.Book.Id,
            ChapterId = courseItem.ChapterId,
            CourseId = courseItem.Chapter.CourseId,
            Title = courseItem.Title,
            FileUrl = BookStorageService.NormalizeInternalBookPdfUrl(courseItem.Book.FileUrl) ?? string.Empty,
            FileType = "PDF",
            FileSize = courseItem.Book.FileSize,
            Position = courseItem.Position
        };
    }

    // =========================================================================
    // PHASE 5A — COURSE ACCESS MODES (FREE vs SEQUENTIAL) & PREREQUISITES
    // =========================================================================

    public async Task<CourseAccessMode> GetCourseAccessModeAsync(int courseId)
    {
        if (courseId <= 0) return CourseAccessMode.Free;
        return await _context.Courses
            .Where(c => c.Id == courseId)
            .Select(c => c.AccessMode)
            .FirstOrDefaultAsync();
    }

    public async Task<CurriculumOperationResult> UpdateCourseAccessModeAsync(int courseId, CourseAccessMode mode, string userId, bool isAdmin)
    {
        if (courseId <= 0) return CurriculumOperationResult.ValidationError("Invalid course ID.");
        var course = await _context.Courses.FirstOrDefaultAsync(c => c.Id == courseId);
        if (course == null) return CurriculumOperationResult.NotFound("Course not found.");

        if (!isAdmin && course.TeacherId != userId)
        {
            return CurriculumOperationResult.Forbidden("You are not authorized to modify settings for this course.");
        }

        course.AccessMode = mode;
        course.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        _logger.LogInformation("Updated Course {CourseId} AccessMode to {Mode} by user {UserId}.", courseId, mode, userId);
        return CurriculumOperationResult.Success(course.Id, course.Title, $"Course access mode set to {mode}.");
    }

    public async Task<List<int>> GetItemPrerequisiteIdsAsync(int courseItemId)
    {
        if (courseItemId <= 0) return new List<int>();
        return await _context.CourseItemPrerequisites
            .Where(p => p.CourseItemId == courseItemId)
            .Select(p => p.RequiredCourseItemId)
            .ToListAsync();
    }

    public async Task<CurriculumOperationResult> SetItemPrerequisitesAsync(int courseItemId, IEnumerable<int> requiredItemIds, string userId, bool isAdmin)
    {
        if (courseItemId <= 0) return CurriculumOperationResult.ValidationError("Invalid course item ID.");

        var item = await _context.CourseItems
            .Include(ci => ci.Chapter)
                .ThenInclude(ch => ch.Course)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId);

        if (item == null) return CurriculumOperationResult.NotFound("Course item not found.");
        var course = item.Chapter.Course;

        if (!isAdmin && course.TeacherId != userId)
        {
            return CurriculumOperationResult.Forbidden("You are not authorized to manage prerequisites for this course.");
        }

        return await SetItemPrerequisitesInternalAsync(courseItemId, requiredItemIds, course.Id);
    }

    private async Task<CurriculumOperationResult> SetItemPrerequisitesInternalAsync(int courseItemId, IEnumerable<int>? requiredItemIds, int courseId)
    {
        var distinctReqIds = (requiredItemIds ?? Enumerable.Empty<int>())
            .Where(id => id > 0 && id != courseItemId)
            .Distinct()
            .ToList();

        if (distinctReqIds.Any())
        {
            var validCount = await _context.CourseItems
                .Where(ci => distinctReqIds.Contains(ci.Id) && ci.Chapter.CourseId == courseId)
                .CountAsync();

            if (validCount != distinctReqIds.Count)
            {
                return CurriculumOperationResult.ValidationError("All prerequisites must belong to the same course.");
            }

            var hasCircular = await _context.CourseItemPrerequisites
                .Where(p => distinctReqIds.Contains(p.CourseItemId) && p.RequiredCourseItemId == courseItemId)
                .AnyAsync();

            if (hasCircular)
            {
                return CurriculumOperationResult.ValidationError("Circular prerequisite dependency detected.");
            }
        }

        var existing = await _context.CourseItemPrerequisites
            .Where(p => p.CourseItemId == courseItemId)
            .ToListAsync();

        _context.CourseItemPrerequisites.RemoveRange(existing);

        foreach (var reqId in distinctReqIds)
        {
            _context.CourseItemPrerequisites.Add(new CourseItemPrerequisite
            {
                CourseItemId = courseItemId,
                RequiredCourseItemId = reqId
            });
        }

        await _context.SaveChangesAsync();
        return CurriculumOperationResult.Success(courseItemId, string.Empty, "Prerequisites updated successfully.");
    }

}
