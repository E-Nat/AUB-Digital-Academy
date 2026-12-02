using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.ViewModels;

namespace AUBDigitalAcademy.Services.Interfaces;

public sealed record CourseCatalogSummary(
    int TotalCourses,
    int PublishedCourses,
    int DraftCourses,
    int ArchivedCourses,
    int TotalModules,
    int TotalItems);

public interface ICourseService
{
    Task<IEnumerable<Course>> GetAllCoursesAsync();
    Task<(PagedResult<Course> PageResult, CourseCatalogSummary Summary)> GetCoursesPagedAsync(
        string? status = null,
        string? search = null,
        int? categoryId = null,
        int page = 1,
        int pageSize = 20);
    Task<Course?> GetCourseByIdAsync(int id);
    Task<Course> CreateCourseAsync(Course course);
    Task<bool> UpdateCourseAsync(Course course);
    Task<CourseDeleteResult> DeleteCourseAsync(int id);
    Task<bool> CourseCodeExistsAsync(string code, int? excludeCourseId = null);
}
