using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Services.Implementations;

public class StudentLearningService : IStudentLearningService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<StudentLearningService> _logger;
    private readonly IHtmlSanitizationService _htmlSanitizer;

    public StudentLearningService(
        ApplicationDbContext context,
        ILogger<StudentLearningService> logger,
        IHtmlSanitizationService? htmlSanitizer = null)
    {
        _context = context;
        _logger = logger;
        _htmlSanitizer = htmlSanitizer ?? new HtmlSanitizationService();
    }
    public async Task<StudentLessonPlayerViewModel?> GetStudentLessonPlayerAsync(int courseId, int lessonId, string? studentId = null, bool allowAdminPreview = false)
    {
        if (courseId <= 0 || lessonId <= 0) return null;

        var course = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Teacher)
            .Include(c => c.Chapters.OrderBy(ch => ch.Position).ThenBy(ch => ch.Id))
                .ThenInclude(ch => ch.CourseItems.OrderBy(ci => ci.Position).ThenBy(ci => ci.Id))
                    .ThenInclude(ci => ci.Lesson)
            .Include(c => c.Chapters)
                .ThenInclude(ch => ch.CourseItems)
                    .ThenInclude(ci => ci.Quiz)
            .FirstOrDefaultAsync(c => c.Id == courseId);

        if (course == null)
        {
            _logger.LogWarning("GetStudentLessonPlayerAsync: Course ID {CourseId} not found.", courseId);
            return null;
        }

        // Flatten all lessons in deterministic curriculum order:
        // 1. Chapter Position ASC, Chapter Id ASC
        // 2. CourseItem Position ASC, CourseItem Id ASC (where Type == Lesson and Lesson != null)
        var orderedLessons = course.Chapters
            .OrderBy(ch => ch.Position)
            .ThenBy(ch => ch.Id)
            .SelectMany(ch => ch.CourseItems
                .Where(ci => ci.Type == ItemType.Lesson && ci.Lesson != null)
                .OrderBy(ci => ci.Position)
                .ThenBy(ci => ci.Id)
                .Select(ci => new
                {
                    Chapter = ch,
                    CourseItem = ci,
                    Lesson = ci.Lesson!
                }))
            .ToList();

        // Locate current lesson by CourseItemId OR Lesson.Id
        var currentIndex = orderedLessons.FindIndex(x => x.CourseItem.Id == lessonId || x.Lesson.Id == lessonId);
        if (currentIndex == -1)
        {
            // Lesson does not exist in this course (ownership mismatch or nonexistent)
            _logger.LogWarning("GetStudentLessonPlayerAsync: Lesson/CourseItem ID {LessonId} does not belong to Course ID {CourseId}.", lessonId, courseId);
            return null;
        }

        var current = orderedLessons[currentIndex];
        var previous = currentIndex > 0 ? orderedLessons[currentIndex - 1] : null;
        var next = currentIndex < orderedLessons.Count - 1 ? orderedLessons[currentIndex + 1] : null;

        // Query real student completion data from SQL Server if studentId is supplied
        HashSet<int> completedItemIds = new();
        HashSet<int> completedLessonIds = new();
        double lastVideoPosition = 0;
        int videoQualifyingPct = 0;
        if (!string.IsNullOrWhiteSpace(studentId))
        {
            var completedRows = await _context.CourseProgresses
                .AsNoTracking()
                .Where(cp => cp.StudentId == studentId && cp.IsCompleted && cp.CourseItem.Chapter.CourseId == courseId)
                .Select(cp => new { cp.CourseItemId, cp.CourseItem.Type })
                .ToListAsync();
            completedItemIds = completedRows.Select(x => x.CourseItemId).ToHashSet();
            completedLessonIds = completedRows.Where(x => x.Type == ItemType.Lesson).Select(x => x.CourseItemId).ToHashSet();

            var videoProg = await _context.VideoLessonProgresses
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.StudentId == studentId && v.CourseItemId == current.CourseItem.Id);
            if (videoProg != null)
            {
                lastVideoPosition = videoProg.LastPositionSeconds;
                videoQualifyingPct = videoProg.VideoDurationSeconds > 0
                    ? Math.Min(100, (int)Math.Round((videoProg.QualifyingWatchedSeconds / videoProg.VideoDurationSeconds) * 100.0))
                    : (videoProg.IsCompleted ? 100 : 0);
            }
        }

        Dictionary<int, List<CourseItemPrerequisite>> prereqMap = new();
        if (course.AccessMode == CourseAccessMode.Sequential)
        {
            var allPrereqs = await _context.CourseItemPrerequisites
                .Where(p => p.CourseItem.Chapter.CourseId == courseId)
                .Include(p => p.RequiredCourseItem)
                .AsNoTracking()
                .ToListAsync();
            prereqMap = allPrereqs.GroupBy(p => p.CourseItemId).ToDictionary(g => g.Key, g => g.ToList());
        }

        var (currentAccessible, currentMissing) = string.IsNullOrWhiteSpace(studentId)
            ? (true, new List<string>())
            : await CheckItemAccessAsync(current.CourseItem.Id, studentId, allowAdminPreview);

        var modules = course.Chapters
            .OrderBy(ch => ch.Position)
            .ThenBy(ch => ch.Id)
            .Select(ch => new StudentPlayerModuleViewModel
            {
                ModuleId = ch.Id,
                Title = ch.Title,
                Position = ch.Position,
                IsCurrentModule = ch.Id == current.Chapter.Id,
                Lessons = ch.CourseItems
                    .Where(ci => (ci.Type == ItemType.Lesson && ci.Lesson != null) || (ci.Type == ItemType.Quiz && ci.Quiz != null && (ci.Quiz.IsPublished || allowAdminPreview)))
                    .OrderBy(ci => ci.Position)
                    .ThenBy(ci => ci.Id)
                    .Select(ci =>
                    {
                        bool isLocked = false;
                        List<string> itemMissing = new();
                        if (!allowAdminPreview && course.AccessMode == CourseAccessMode.Sequential && prereqMap.TryGetValue(ci.Id, out var pList))
                        {
                            foreach (var p in pList)
                            {
                                if (!completedItemIds.Contains(p.RequiredCourseItemId))
                                {
                                    isLocked = true;
                                    itemMissing.Add(p.RequiredCourseItem?.Title ?? $"Item #{p.RequiredCourseItemId}");
                                }
                            }
                        }

                        return new StudentPlayerLessonItemViewModel
                        {
                            CourseItemId = ci.Id,
                            LessonId = ci.Lesson?.Id ?? 0,
                            QuizId = ci.Quiz?.Id,
                            Type = ci.Type,
                            Title = ci.Title,
                            Position = ci.Position,
                            HasVideo = ci.Lesson != null && VideoStorageService.IsInternalVideoUrl(ci.Lesson.VideoUrl),
                            HasContent = ci.Lesson != null && !string.IsNullOrWhiteSpace(ci.Lesson.ContentHtml),
                            IsCurrent = ci.Id == current.CourseItem.Id,
                            IsCompleted = completedItemIds.Contains(ci.Id),
                            IsLocked = isLocked,
                            MissingPrerequisites = itemMissing
                        };
                    }).ToList()
            }).ToList();

        return new StudentLessonPlayerViewModel
        {
            CourseId = course.Id,
            CourseCode = course.Code,
            CourseTitle = course.Title,
            TeacherName = course.Teacher?.FullName ?? "Instructor",
            ModuleId = current.Chapter.Id,
            ModuleTitle = current.Chapter.Title,
            ModulePosition = current.Chapter.Position,
            CourseItemId = current.CourseItem.Id,
            LessonId = current.Lesson.Id,
            LessonTitle = current.CourseItem.Title,
            LessonPosition = current.CourseItem.Position,
            ContentHtml = _htmlSanitizer.SanitizeLessonHtml(current.Lesson.ContentHtml),
            VideoUrl = VideoStorageService.NormalizeInternalVideoUrl(current.Lesson.VideoUrl),
            IsCompleted = completedItemIds.Contains(current.CourseItem.Id),
            IsLocked = !currentAccessible,
            MissingPrerequisites = currentMissing,
            AccessMode = course.AccessMode,
            LastVideoPositionSeconds = lastVideoPosition,
            VideoQualifyingPercentage = videoQualifyingPct,
            CurrentLessonIndex = currentIndex + 1,
            TotalLessonsCount = orderedLessons.Count,
            CompletedLessonsCount = completedLessonIds.Count,
            PreviousLesson = previous == null ? null : new StudentLessonNavigationItemViewModel
            {
                CourseItemId = previous.CourseItem.Id,
                LessonId = previous.Lesson.Id,
                Title = previous.CourseItem.Title,
                ModulePosition = previous.Chapter.Position,
                LessonPosition = previous.CourseItem.Position
            },
            NextLesson = next == null ? null : new StudentLessonNavigationItemViewModel
            {
                CourseItemId = next.CourseItem.Id,
                LessonId = next.Lesson.Id,
                Title = next.CourseItem.Title,
                ModulePosition = next.Chapter.Position,
                LessonPosition = next.CourseItem.Position
            },
            Modules = modules
        };
    }

    public async Task<int?> GetFirstLessonIdAsync(int courseId)
    {
        if (courseId <= 0) return null;

        var course = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Chapters.OrderBy(ch => ch.Position).ThenBy(ch => ch.Id))
                .ThenInclude(ch => ch.CourseItems.OrderBy(ci => ci.Position).ThenBy(ci => ci.Id))
                    .ThenInclude(ci => ci.Lesson)
            .FirstOrDefaultAsync(c => c.Id == courseId);

        if (course == null) return null;

        var firstLesson = course.Chapters
            .OrderBy(ch => ch.Position)
            .ThenBy(ch => ch.Id)
            .SelectMany(ch => ch.CourseItems
                .Where(ci => ci.Type == ItemType.Lesson && ci.Lesson != null)
                .OrderBy(ci => ci.Position)
                .ThenBy(ci => ci.Id))
            .FirstOrDefault();

        return firstLesson?.Id;
    }

    public async Task<CurriculumOperationResult> MarkLessonCompleteAsync(string studentId, int courseId, int courseItemId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
        {
            return CurriculumOperationResult.ValidationError("Student ID is required.");
        }

        if (courseId <= 0 || courseItemId <= 0)
        {
            return CurriculumOperationResult.ValidationError("Invalid course ID or lesson ID.");
        }

        // Verify lesson exists and belongs to a chapter in the specified course
        var courseItem = await _context.CourseItems
            .Include(ci => ci.Chapter)
            .Include(ci => ci.Lesson)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId);

        if (courseItem == null || courseItem.Chapter == null)
        {
            _logger.LogWarning("MarkLessonCompleteAsync: CourseItem ID {CourseItemId} not found.", courseItemId);
            return CurriculumOperationResult.NotFound("Lesson not found.");
        }

        if (courseItem.Chapter.CourseId != courseId)
        {
            _logger.LogWarning("MarkLessonCompleteAsync: CourseItem ID {CourseItemId} belongs to Course {ActualCourseId}, not requested Course {RequestedCourseId}.",
                courseItemId, courseItem.Chapter.CourseId, courseId);
            return CurriculumOperationResult.ValidationError("Lesson does not belong to the specified course.");
        }

        // Check prerequisites in Sequential access mode
        var (isAccessible, missingPrereqs) = await CheckItemAccessAsync(courseItemId, studentId);
        if (!isAccessible)
        {
            _logger.LogWarning("MarkLessonCompleteAsync: Student {StudentId} blocked by prerequisites for item {CourseItemId}: {Missing}",
                studentId, courseItemId, string.Join(", ", missingPrereqs));
            return CurriculumOperationResult.ValidationError($"Prerequisites not met. Please complete: {string.Join(", ", missingPrereqs)}.");
        }

        // Idempotent duplicate check: Check if CourseProgress already exists for this student and CourseItem
        var existingProgress = await _context.CourseProgresses
            .FirstOrDefaultAsync(cp => cp.StudentId == studentId && cp.CourseItemId == courseItemId);

        if (existingProgress != null)
        {
            _logger.LogInformation("MarkLessonCompleteAsync: Lesson ID {CourseItemId} is already completed by student {StudentId}.", courseItemId, studentId);
            return CurriculumOperationResult.Success(courseItemId, courseItem.Title, "Lesson is already marked as complete.");
        }

        // Gate internal uploaded video lessons: require >= 90% qualifying watched playback before completion
        if (courseItem.Type == ItemType.Lesson && courseItem.Lesson != null && VideoStorageService.IsInternalVideoUrl(courseItem.Lesson.VideoUrl))
        {
            var videoProgress = await _context.VideoLessonProgresses
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.StudentId == studentId && v.CourseItemId == courseItemId);
            bool videoCompleted = videoProgress != null &&
                                  (videoProgress.IsCompleted ||
                                   (videoProgress.VideoDurationSeconds > 0 &&
                                    (videoProgress.QualifyingWatchedSeconds / videoProgress.VideoDurationSeconds) >= 0.90));
            if (!videoCompleted)
            {
                return CurriculumOperationResult.ValidationError("Please watch at least 90% of the lesson video before marking this lesson as complete.");
            }
        }

        // Create new completion record in SQL Server
        var progress = new CourseProgress
        {
            StudentId = studentId,
            CourseItemId = courseItemId,
            IsCompleted = true,
            CompletedAt = DateTime.UtcNow
        };

        _context.CourseProgresses.Add(progress);

        try
        {
            await _context.SaveChangesAsync();
            _logger.LogInformation("MarkLessonCompleteAsync: Successfully recorded completion for student {StudentId}, Lesson ID {CourseItemId}.", studentId, courseItemId);

            // Check course milestone (100% completion)
            try
            {
                var totalLessonsInCourse = await _context.CourseItems
                    .CountAsync(ci => ci.Chapter.CourseId == courseId && ci.Type == ItemType.Lesson);

                var completedLessonsInCourse = await _context.CourseProgresses
                    .CountAsync(cp => cp.StudentId == studentId && cp.CourseItem.Chapter.CourseId == courseId && cp.CourseItem.Type == ItemType.Lesson);

                if (totalLessonsInCourse > 0 && completedLessonsInCourse >= totalLessonsInCourse)
                {
                    var alreadyNotified = await _context.Notifications.AnyAsync(n =>
                        n.UserId == studentId &&
                        n.Type == NotificationType.CourseMilestone &&
                        n.TargetUrl == $"/Student/Course/{courseId}");

                    if (!alreadyNotified)
                    {
                        var courseObj = await _context.Courses.FindAsync(courseId);
                        var milestoneNotif = new Notification
                        {
                            UserId = studentId,
                            Type = NotificationType.CourseMilestone,
                            Title = "Course Milestone: 100% Completed!",
                            Message = $"Congratulations! You have completed all lessons in {courseObj?.Title ?? "your course"}.",
                            TargetUrl = $"/Student/Course/{courseId}",
                            IsRead = false,
                            CreatedAt = DateTime.UtcNow
                        };
                        _context.Notifications.Add(milestoneNotif);
                        await _context.SaveChangesAsync();
                    }
                }
            }
            catch (Exception milestoneEx)
            {
                _logger.LogWarning(milestoneEx, "Failed to check or dispatch milestone notification for student {StudentId}.", studentId);
            }

            return CurriculumOperationResult.Success(courseItemId, courseItem.Title, "Lesson marked as complete.");
        }
        catch (DbUpdateException ex)
        {
            // Concurrent request safety: Unique composite index on {StudentId, CourseItemId} prevents duplicates
            _logger.LogWarning(ex, "MarkLessonCompleteAsync: Concurrency duplicate caught by unique index for student {StudentId}, Lesson {CourseItemId}.", studentId, courseItemId);
            return CurriculumOperationResult.Success(courseItemId, courseItem.Title, "Lesson is already marked as complete.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MarkLessonCompleteAsync: Unexpected error saving progress for student {StudentId}, Lesson {CourseItemId}.", studentId, courseItemId);
            return CurriculumOperationResult.Failed($"Failed to record completion: {ex.Message}");
        }
    }

    public async Task<VideoHeartbeatResult> RecordVideoHeartbeatAsync(
        string studentId,
        int courseId,
        int courseItemId,
        double currentPositionSeconds,
        double videoDurationSeconds,
        double segmentStartSeconds,
        double segmentEndSeconds,
        bool isPlaybackAdvance)
    {
        if (string.IsNullOrWhiteSpace(studentId) || courseId <= 0 || courseItemId <= 0)
        {
            return new VideoHeartbeatResult(false, 0, 0, false, 0, "Invalid video heartbeat parameters.");
        }

        var isEnrolled = await _context.Enrollments.AsNoTracking().AnyAsync(e => e.StudentId == studentId && e.CourseId == courseId);
        if (!isEnrolled)
        {
            return new VideoHeartbeatResult(false, 0, 0, false, 0, "Student is not enrolled in this course.");
        }

        var courseItem = await _context.CourseItems
            .AsNoTracking()
            .Include(ci => ci.Chapter)
            .Include(ci => ci.Lesson)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Lesson);

        if (courseItem == null || courseItem.Chapter == null || courseItem.Chapter.CourseId != courseId ||
            courseItem.Lesson == null || !VideoStorageService.IsInternalVideoUrl(courseItem.Lesson.VideoUrl))
        {
            return new VideoHeartbeatResult(false, 0, 0, false, 0, "Video lesson not found in this course.");
        }

        var progress = await _context.VideoLessonProgresses
            .FirstOrDefaultAsync(v => v.StudentId == studentId && v.CourseItemId == courseItemId);

        if (progress == null)
        {
            progress = new VideoLessonProgress
            {
                StudentId = studentId,
                CourseItemId = courseItemId,
                WatchedIntervalsJson = "[]",
                LastActivityAt = DateTime.UtcNow
            };
            _context.VideoLessonProgresses.Add(progress);
        }

        if (videoDurationSeconds > 0)
        {
            progress.VideoDurationSeconds = videoDurationSeconds;
        }

        double effectiveDuration = progress.VideoDurationSeconds;
        double clampedPos = effectiveDuration > 0
            ? Math.Clamp(currentPositionSeconds, 0, effectiveDuration)
            : Math.Max(0, currentPositionSeconds);
        progress.LastPositionSeconds = clampedPos;
        progress.LastActivityAt = DateTime.UtcNow;

        var intervals = DeserializeIntervals(progress.WatchedIntervalsJson);

        // Anti-seek rule: only accept continuous forward playback segments <= 15s per heartbeat
        if (isPlaybackAdvance && segmentStartSeconds >= 0 && segmentEndSeconds > segmentStartSeconds)
        {
            double clampedStart = effectiveDuration > 0 ? Math.Clamp(segmentStartSeconds, 0, effectiveDuration) : segmentStartSeconds;
            double clampedEnd = effectiveDuration > 0 ? Math.Clamp(segmentEndSeconds, 0, effectiveDuration) : segmentEndSeconds;
            double span = clampedEnd - clampedStart;

            if (span > 0 && span <= 15.0)
            {
                progress.WatchedDurationSeconds += span;
                intervals.Add(new[] { Math.Round(clampedStart, 2), Math.Round(clampedEnd, 2) });
            }
        }

        var merged = MergeIntervals(intervals);
        double qualifying = merged.Sum(iv => iv[1] - iv[0]);
        progress.WatchedIntervalsJson = JsonSerializer.Serialize(merged);
        progress.QualifyingWatchedSeconds = Math.Round(qualifying, 2);

        int pct = effectiveDuration > 0
            ? Math.Min(100, (int)Math.Round((progress.QualifyingWatchedSeconds / effectiveDuration) * 100.0))
            : 0;

        bool reachedThreshold = effectiveDuration > 0 && (progress.QualifyingWatchedSeconds / effectiveDuration) >= 0.90;
        if (reachedThreshold && !progress.IsCompleted)
        {
            progress.IsCompleted = true;
            progress.CompletedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();

        if (progress.IsCompleted)
        {
            await MarkLessonCompleteAsync(studentId, courseId, courseItemId);
        }

        return new VideoHeartbeatResult(
            true,
            progress.QualifyingWatchedSeconds,
            progress.IsCompleted ? Math.Max(90, pct) : pct,
            progress.IsCompleted,
            progress.LastPositionSeconds);
    }

    private static List<double[]> DeserializeIntervals(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<double[]>();
        try
        {
            var parsed = JsonSerializer.Deserialize<List<double[]>>(json);
            return parsed?.Where(iv => iv != null && iv.Length == 2 && iv[1] > iv[0]).ToList() ?? new List<double[]>();
        }
        catch
        {
            return new List<double[]>();
        }
    }

    private static List<double[]> MergeIntervals(List<double[]> intervals)
    {
        if (intervals.Count == 0) return new List<double[]>();

        var ordered = intervals.OrderBy(iv => iv[0]).ThenBy(iv => iv[1]).ToList();
        var merged = new List<double[]> { new[] { ordered[0][0], ordered[0][1] } };

        for (int i = 1; i < ordered.Count; i++)
        {
            var last = merged[^1];
            var curr = ordered[i];
            if (curr[0] <= last[1] + 1.0)
            {
                last[1] = Math.Max(last[1], curr[1]);
            }
            else
            {
                merged.Add(new[] { curr[0], curr[1] });
            }
        }

        return merged;
    }

    public async Task<int> GetStudentCompletedLessonsCountAsync(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId)) return 0;

        return await _context.CourseProgresses
            .AsNoTracking()
            .CountAsync(cp => cp.StudentId == studentId && cp.IsCompleted && cp.CourseItem.Type == ItemType.Lesson);
    }

    public async Task<Dictionary<int, (int TotalLessons, int CompletedLessons)>> GetStudentCoursesProgressAsync(string studentId, IEnumerable<int> courseIds)
    {
        var result = new Dictionary<int, (int TotalLessons, int CompletedLessons)>();
        var idList = courseIds.Where(id => id > 0).Distinct().ToList();
        if (idList.Count == 0) return result;

        // Total learnable lessons per course
        var totalLessonsMap = await _context.CourseItems
            .AsNoTracking()
            .Where(ci => ci.Type == ItemType.Lesson && idList.Contains(ci.Chapter.CourseId))
            .GroupBy(ci => ci.Chapter.CourseId)
            .Select(g => new { CourseId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CourseId, x => x.Count);

        // Completed lessons per course for student
        Dictionary<int, int> completedLessonsMap = new();
        if (!string.IsNullOrWhiteSpace(studentId))
        {
            completedLessonsMap = await _context.CourseProgresses
                .AsNoTracking()
                .Where(cp => cp.StudentId == studentId && cp.IsCompleted && cp.CourseItem.Type == ItemType.Lesson && idList.Contains(cp.CourseItem.Chapter.CourseId))
                .GroupBy(cp => cp.CourseItem.Chapter.CourseId)
                .Select(g => new { CourseId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CourseId, x => x.Count);
        }

        foreach (var cId in idList)
        {
            var total = totalLessonsMap.GetValueOrDefault(cId, 0);
            var completed = completedLessonsMap.GetValueOrDefault(cId, 0);
            result[cId] = (total, completed);
        }

        return result;
    }

    public async Task<Dictionary<int, (int TotalVideoLessons, int CompletedVideoLessons, DateTime? LastActivityAt)>> GetStudentCoursesVideoProgressAsync(
        string studentId, IEnumerable<int> courseIds)
    {
        var result = new Dictionary<int, (int TotalVideoLessons, int CompletedVideoLessons, DateTime? LastActivityAt)>();
        var idList = courseIds.Where(id => id > 0).Distinct().ToList();
        if (idList.Count == 0) return result;

        var totalVideoMap = await _context.CourseItems
            .AsNoTracking()
            .Where(ci => ci.Type == ItemType.Lesson &&
                         ci.Lesson != null &&
                         ci.Lesson.VideoUrl != null &&
                         ci.Lesson.VideoUrl.StartsWith("/Student/Video/") &&
                         idList.Contains(ci.Chapter.CourseId))
            .GroupBy(ci => ci.Chapter.CourseId)
            .Select(g => new { CourseId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CourseId, x => x.Count);

        Dictionary<int, (int CompletedCount, DateTime? LastActivityAt)> studentVideoMap = new();
        if (!string.IsNullOrWhiteSpace(studentId))
        {
            studentVideoMap = await _context.VideoLessonProgresses
                .AsNoTracking()
                .Where(v => v.StudentId == studentId &&
                            v.CourseItem.Type == ItemType.Lesson &&
                            v.CourseItem.Lesson != null &&
                            v.CourseItem.Lesson.VideoUrl != null &&
                            v.CourseItem.Lesson.VideoUrl.StartsWith("/Student/Video/") &&
                            idList.Contains(v.CourseItem.Chapter.CourseId))
                .GroupBy(v => v.CourseItem.Chapter.CourseId)
                .Select(g => new
                {
                    CourseId = g.Key,
                    CompletedCount = g.Count(v => v.IsCompleted),
                    LastActivityAt = g.Max(v => (DateTime?)v.LastActivityAt)
                })
                .ToDictionaryAsync(x => x.CourseId, x => (x.CompletedCount, x.LastActivityAt));
        }

        foreach (var cId in idList)
        {
            var total = totalVideoMap.GetValueOrDefault(cId, 0);
            var (completed, lastAt) = studentVideoMap.GetValueOrDefault(cId, (0, null));
            result[cId] = (total, completed, lastAt);
        }

        return result;
    }

    // =========================================================================
    // PHASE 4 — SHARED CURRICULUM NAVIGATION HELPER
    // =========================================================================

    private static bool IsQuizVisibleToStudent(CourseItem ci, bool allowAdminPreview = false) =>
        ci.Type != ItemType.Quiz || (ci.Quiz != null && (ci.Quiz.IsPublished || allowAdminPreview));

    public async Task<(List<StudentPlayerModuleViewModel> Modules, int CompletedLessonsCount, int TotalLessonsCount, int ProgressPercentage)> BuildStudentCurriculumNavigationAsync(
        int courseId,
        string studentId,
        int currentCourseItemId,
        int currentChapterId,
        bool allowAdminPreview = false)
    {
        var course = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Chapters.OrderBy(ch => ch.Position))
                .ThenInclude(ch => ch.CourseItems.OrderBy(ci => ci.Position))
                    .ThenInclude(ci => ci.Lesson)
            .Include(c => c.Chapters)
                .ThenInclude(ch => ch.CourseItems)
                    .ThenInclude(ci => ci.Quiz)
            .Include(c => c.Chapters)
                .ThenInclude(ch => ch.CourseItems)
                    .ThenInclude(ci => ci.Assignment)
            .Include(c => c.Chapters)
                .ThenInclude(ch => ch.CourseItems)
                    .ThenInclude(ci => ci.Book)
            .FirstOrDefaultAsync(c => c.Id == courseId);

        if (course == null)
        {
            return (new List<StudentPlayerModuleViewModel>(), 0, 0, 0);
        }

        var completedRows = await _context.CourseProgresses
            .AsNoTracking()
            .Where(cp => cp.StudentId == studentId && cp.IsCompleted && cp.CourseItem.Chapter.CourseId == courseId)
            .Select(cp => new { cp.CourseItemId, cp.CourseItem.Type })
            .ToListAsync();
        var completedItemIds = completedRows.Select(x => x.CourseItemId).ToHashSet();
        var completedLessonIds = completedRows.Where(x => x.Type == ItemType.Lesson).Select(x => x.CourseItemId).ToHashSet();

        // Quiz submissions for passed status
        var quizSubmissions = await _context.QuizSubmissions
            .AsNoTracking()
            .Where(qs => qs.StudentId == studentId && qs.Quiz.CourseItem.Chapter.CourseId == courseId)
            .ToListAsync();
        var quizPassedMap = quizSubmissions
            .GroupBy(qs => qs.QuizId)
            .ToDictionary(g => g.Key, g => new { HasPassed = g.Any(s => s.IsPassed), BestScore = g.Max(s => s.Score) });

        // Assignment submissions for completed status
        var assignmentSubmissions = await _context.AssignmentSubmissions
            .AsNoTracking()
            .Where(s => s.StudentId == studentId && s.Assignment.CourseItem.Chapter.CourseId == courseId)
            .ToListAsync();
        var assignmentCompletedMap = assignmentSubmissions
            .GroupBy(s => s.AssignmentId)
            .ToDictionary(g => g.Key, g => g.Any(s => s.Status == SubmissionStatus.Graded || s.Status == SubmissionStatus.Submitted || s.Status == SubmissionStatus.Late));

        var allItems = course.Chapters.SelectMany(ch => ch.CourseItems).ToList();
        var totalLessons = allItems.Count(ci => ci.Type == ItemType.Lesson);

        Dictionary<int, List<CourseItemPrerequisite>> prereqMap = new();
        if (course.AccessMode == CourseAccessMode.Sequential)
        {
            var allPrereqs = await _context.CourseItemPrerequisites
                .Where(p => p.CourseItem.Chapter.CourseId == courseId)
                .Include(p => p.RequiredCourseItem)
                .AsNoTracking()
                .ToListAsync();
            prereqMap = allPrereqs.GroupBy(p => p.CourseItemId).ToDictionary(g => g.Key, g => g.ToList());
        }

        var modules = course.Chapters
            .OrderBy(ch => ch.Position)
            .ThenBy(ch => ch.Id)
            .Select(ch => new StudentPlayerModuleViewModel
            {
                ModuleId = ch.Id,
                Title = ch.Title,
                Position = ch.Position,
                IsCurrentModule = ch.Id == currentChapterId,
                Lessons = ch.CourseItems
                    .Where(ci => IsQuizVisibleToStudent(ci, allowAdminPreview))
                    .OrderBy(ci => ci.Position)
                    .ThenBy(ci => ci.Id)
                    .Select(ci =>
                    {
                        bool isPassedQuiz = false;
                        double? bestQuizScore = null;
                        if (ci.Quiz != null && quizPassedMap.TryGetValue(ci.Quiz.Id, out var qStat))
                        {
                            isPassedQuiz = qStat.HasPassed;
                            bestQuizScore = qStat.BestScore;
                        }

                        bool isCompleted = completedItemIds.Contains(ci.Id);
                        if (ci.Type == ItemType.Quiz && isPassedQuiz) isCompleted = true;
                        if (ci.Type == ItemType.Assignment && ci.Assignment != null && assignmentCompletedMap.TryGetValue(ci.Assignment.Id, out var aComp) && aComp)
                        {
                            isCompleted = true;
                        }

                        bool isLocked = false;
                        List<string> missingTitles = new();
                        if (!allowAdminPreview && course.AccessMode == CourseAccessMode.Sequential && prereqMap.TryGetValue(ci.Id, out var itemPrereqs) && itemPrereqs.Count > 0)
                        {
                            foreach (var req in itemPrereqs)
                            {
                                bool reqDone = completedItemIds.Contains(req.RequiredCourseItemId);
                                if (!reqDone)
                                {
                                    if (req.RequiredCourseItem != null && req.RequiredCourseItem.Type == ItemType.Quiz &&
                                        quizPassedMap.TryGetValue(req.RequiredCourseItemId, out var qP) && qP.HasPassed)
                                    {
                                        reqDone = true;
                                    }
                                    else if (req.RequiredCourseItem != null && req.RequiredCourseItem.Type == ItemType.Assignment &&
                                             req.RequiredCourseItem.Assignment != null &&
                                             assignmentCompletedMap.TryGetValue(req.RequiredCourseItem.Assignment.Id, out var aP) && aP)
                                    {
                                        reqDone = true;
                                    }
                                }

                                if (!reqDone)
                                {
                                    isLocked = true;
                                    missingTitles.Add(req.RequiredCourseItem?.Title ?? $"Item #{req.RequiredCourseItemId}");
                                }
                            }
                        }

                        return new StudentPlayerLessonItemViewModel
                        {
                            CourseItemId = ci.Id,
                            LessonId = ci.Lesson?.Id ?? 0,
                            QuizId = ci.Quiz?.Id,
                            AssignmentId = ci.Assignment?.Id,
                            BookId = ci.Book?.Id,
                            Type = ci.Type,
                            Title = ci.Title,
                            Position = ci.Position,
                            HasVideo = ci.Lesson != null && VideoStorageService.IsInternalVideoUrl(ci.Lesson.VideoUrl),
                            HasContent = ci.Lesson != null && !string.IsNullOrWhiteSpace(ci.Lesson.ContentHtml),
                            IsCurrent = ci.Id == currentCourseItemId,
                            IsCompleted = isCompleted,
                            IsLocked = isLocked,
                            MissingPrerequisites = missingTitles,
                            HasPassedQuiz = isPassedQuiz,
                            BestQuizScore = bestQuizScore
                        };
                    }).ToList()
            }).ToList();

        int totalCompleted = completedLessonIds.Count;
        int progressPct = totalLessons > 0 ? (int)Math.Round((double)totalCompleted / totalLessons * 100) : 0;
        if (progressPct > 100) progressPct = 100;

        return (modules, totalCompleted, totalLessons, progressPct);
    }

    // =========================================================================
    // PHASE 4 — BOOK READER
    // =========================================================================

    public async Task<StudentBookViewModel?> GetStudentBookAsync(int courseId, int courseItemId, string studentId, bool allowAdminPreview = false)
    {
        if (courseId <= 0 || courseItemId <= 0 || string.IsNullOrWhiteSpace(studentId)) return null;

        var isEnrolled = await _context.Enrollments.AnyAsync(e => e.StudentId == studentId && e.CourseId == courseId);
        if (!isEnrolled && !allowAdminPreview)
        {
            _logger.LogWarning("GetStudentBookAsync: Student {StudentId} is not enrolled in Course {CourseId}.", studentId, courseId);
            return null;
        }

        var courseItem = await _context.CourseItems
            .AsNoTracking()
            .Include(ci => ci.Chapter)
                .ThenInclude(ch => ch.Course)
                    .ThenInclude(c => c!.Teacher)
            .Include(ci => ci.Book)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Book);

        if (courseItem == null || courseItem.Book == null || courseItem.Chapter == null)
        {
            _logger.LogWarning("GetStudentBookAsync: Book CourseItem ID {CourseItemId} not found.", courseItemId);
            return null;
        }

        if (courseItem.Chapter.CourseId != courseId)
        {
            _logger.LogWarning("GetStudentBookAsync: CourseItem {CourseItemId} does not belong to Course {CourseId}.", courseItemId, courseId);
            return null;
        }

        var book = courseItem.Book;
        var course = courseItem.Chapter.Course!;

        var (isBookAccessible, missingBookPrereqs) = await CheckItemAccessAsync(courseItemId, studentId, allowAdminPreview);

        // Auto mark as completed for enrolled students only (Admin preview is strictly read-only and requires unlocked access)
        bool shouldMarkComplete = !allowAdminPreview && isBookAccessible;
        if (shouldMarkComplete)
        {
            await MarkLessonCompleteAsync(studentId, courseId, courseItemId);
        }

        var nav = await BuildStudentCurriculumNavigationAsync(courseId, studentId, courseItemId, courseItem.ChapterId, allowAdminPreview);

        var safeFileUrl = BookStorageService.NormalizeInternalBookPdfUrl(book.FileUrl) ?? string.Empty;
        string fileType = "PDF";

        return new StudentBookViewModel
        {
            CourseId = course.Id,
            CourseCode = course.Code,
            CourseTitle = course.Title,
            TeacherName = course.Teacher?.FullName ?? course.Teacher?.UserName,
            ModuleId = courseItem.Chapter.Id,
            ModuleTitle = courseItem.Chapter.Title,
            ModulePosition = courseItem.Chapter.Position,
            CourseItemId = courseItem.Id,
            BookId = book.Id,
            Title = courseItem.Title,
            Position = courseItem.Position,
            FileUrl = safeFileUrl,
            FileType = fileType,
            FileSize = book.FileSize,
            IsCompleted = shouldMarkComplete,
            IsLocked = !isBookAccessible,
            MissingPrerequisites = missingBookPrereqs,
            Modules = nav.Modules,
            CourseProgressPercentage = nav.ProgressPercentage,
            CompletedLessonsCount = nav.CompletedLessonsCount,
            TotalLessonsCount = nav.TotalLessonsCount
        };
    }

    public async Task<(bool IsAccessible, List<string> MissingPrerequisites)> CheckItemAccessAsync(int courseItemId, string studentId, bool allowAdminPreview = false)
    {
        if (allowAdminPreview) return (true, new List<string>());
        if (courseItemId <= 0 || string.IsNullOrWhiteSpace(studentId)) return (false, new List<string> { "Invalid item or student." });

        var item = await _context.CourseItems
            .Include(ci => ci.Chapter)
                .ThenInclude(ch => ch.Course)
            .AsNoTracking()
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId);

        if (item == null || item.Chapter?.Course == null) return (false, new List<string> { "Item not found." });
        var course = item.Chapter.Course;

        if (course.AccessMode == CourseAccessMode.Free)
        {
            return (true, new List<string>());
        }

        var prerequisites = await _context.CourseItemPrerequisites
            .Include(p => p.RequiredCourseItem)
            .Where(p => p.CourseItemId == courseItemId)
            .AsNoTracking()
            .ToListAsync();

        if (!prerequisites.Any())
        {
            return (true, new List<string>());
        }

        var reqIds = prerequisites.Select(p => p.RequiredCourseItemId).ToList();

        var completedProgressIds = await _context.CourseProgresses
            .Where(cp => cp.StudentId == studentId && cp.IsCompleted && reqIds.Contains(cp.CourseItemId))
            .Select(cp => cp.CourseItemId)
            .ToListAsync();

        var completedVideoIds = await _context.VideoLessonProgresses
            .Where(vp => vp.StudentId == studentId && vp.IsCompleted && reqIds.Contains(vp.CourseItemId))
            .Select(vp => vp.CourseItemId)
            .ToListAsync();

        var passedQuizIds = await _context.QuizSubmissions
            .Where(qs => qs.StudentId == studentId && qs.IsPassed && reqIds.Contains(qs.Quiz.CourseItemId))
            .Select(qs => qs.Quiz.CourseItemId)
            .ToListAsync();

        var submittedAssignmentIds = await _context.AssignmentSubmissions
            .Where(s => s.StudentId == studentId && reqIds.Contains(s.Assignment.CourseItemId) &&
                        (s.Status == SubmissionStatus.Graded || s.Status == SubmissionStatus.Submitted || s.Status == SubmissionStatus.Late))
            .Select(s => s.Assignment.CourseItemId)
            .ToListAsync();

        var completedSet = completedProgressIds
            .Concat(completedVideoIds)
            .Concat(passedQuizIds)
            .Concat(submittedAssignmentIds)
            .ToHashSet();

        var missing = prerequisites
            .Where(p => !completedSet.Contains(p.RequiredCourseItemId))
            .Select(p => p.RequiredCourseItem?.Title ?? $"Item #{p.RequiredCourseItemId}")
            .Distinct()
            .ToList();

        if (missing.Any())
        {
            return (false, missing);
        }

        return (true, new List<string>());
    }
}
