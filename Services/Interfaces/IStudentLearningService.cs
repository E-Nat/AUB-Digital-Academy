using AUBDigitalAcademy.Models.ViewModels;

namespace AUBDigitalAcademy.Services.Interfaces;

/// <summary>
/// Manages student learning playback, progress tracking, video heartbeats, book viewing, and access gating.
/// </summary>
public interface IStudentLearningService
{
    Task<StudentLessonPlayerViewModel?> GetStudentLessonPlayerAsync(int courseId, int lessonId, string? studentId = null, bool allowAdminPreview = false);

    Task<int?> GetFirstLessonIdAsync(int courseId);

    Task<CurriculumOperationResult> MarkLessonCompleteAsync(string studentId, int courseId, int courseItemId);

    Task<VideoHeartbeatResult> RecordVideoHeartbeatAsync(
        string studentId,
        int courseId,
        int courseItemId,
        double currentPositionSeconds,
        double videoDurationSeconds,
        double segmentStartSeconds,
        double segmentEndSeconds,
        bool isPlaybackAdvance);

    Task<int> GetStudentCompletedLessonsCountAsync(string studentId);

    Task<Dictionary<int, (int TotalLessons, int CompletedLessons)>> GetStudentCoursesProgressAsync(string studentId, IEnumerable<int> courseIds);

    Task<Dictionary<int, (int TotalVideoLessons, int CompletedVideoLessons, DateTime? LastActivityAt)>> GetStudentCoursesVideoProgressAsync(string studentId, IEnumerable<int> courseIds);

    Task<StudentBookViewModel?> GetStudentBookAsync(int courseId, int courseItemId, string studentId, bool allowAdminPreview = false);

    Task<(bool IsAccessible, List<string> MissingPrerequisites)> CheckItemAccessAsync(int courseItemId, string studentId, bool allowAdminPreview = false);

    Task<(List<StudentPlayerModuleViewModel> Modules, int CompletedLessonsCount, int TotalLessonsCount, int ProgressPercentage)> BuildStudentCurriculumNavigationAsync(
        int courseId,
        string studentId,
        int currentCourseItemId,
        int currentChapterId,
        bool allowAdminPreview = false);
}

public sealed record VideoHeartbeatResult(
    bool Success,
    double QualifyingWatchedSeconds,
    int WatchedPercentage,
    bool IsCompleted,
    double LastPositionSeconds,
    string? ErrorMessage = null);
