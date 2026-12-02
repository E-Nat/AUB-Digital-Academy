using AUBDigitalAcademy.Models;

namespace AUBDigitalAcademy.Models.ViewModels;

public class CourseManagementViewModel
{
    public List<Course> Courses { get; set; } = new();
    public CourseCreateViewModel CreateModel { get; set; } = new();
    public CourseEditViewModel EditModel { get; set; } = new();

    // Server-side KPI overrides (fall back to Courses collection counts when instantiated directly in tests)
    public int? TotalCoursesCount { get; set; }
    public int? PublishedCoursesCount { get; set; }
    public int? DraftCoursesCount { get; set; }
    public int? ArchivedCoursesCount { get; set; }
    public int? TotalModulesCount { get; set; }
    public int? TotalLessonsCount { get; set; }

    // Pagination & active filters
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalFilteredCount { get; set; }
    public string CurrentStatus { get; set; } = "all";
    public string CurrentSearch { get; set; } = string.Empty;
    public int? CurrentCategoryId { get; set; }

    // Summary KPIs
    public int TotalCourses => TotalCoursesCount ?? Courses.Count;
    public int PublishedCourses => PublishedCoursesCount ?? Courses.Count(c => c.Status == Enums.CourseStatus.Published);
    public int DraftCourses => DraftCoursesCount ?? Courses.Count(c => c.Status == Enums.CourseStatus.Draft);
    public int ArchivedCourses => ArchivedCoursesCount ?? Courses.Count(c => c.Status == Enums.CourseStatus.Archived);
    public int TotalModules => TotalModulesCount ?? Courses.Sum(c => c.Chapters?.Count ?? 0);
    public int TotalLessons => TotalLessonsCount ?? Courses.Sum(c => c.Chapters?.Sum(ch => ch.CourseItems?.Count ?? 0) ?? 0);
}
