using AUBDigitalAcademy.Models.Enums;

namespace AUBDigitalAcademy.Models.ViewModels;

public class AcademicCategoryItemViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int MajorsCount { get; set; }
    public int CoursesCount { get; set; }
}

public class AcademicMajorItemViewModel
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public int CoursesCount { get; set; }
}

public class AcademicSemesterItemViewModel
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public bool IsCurrent { get; set; }
    public int CoursesCount { get; set; }
}

public class AcademicCurriculumCourseItemViewModel
{
    public int CourseId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public string? TeacherAvatar { get; set; }
    public string MajorCode { get; set; } = string.Empty;
    public string MajorName { get; set; } = string.Empty;
    public string SemesterCode { get; set; } = string.Empty;
    public string SemesterName { get; set; } = string.Empty;
    public CourseStatus Status { get; set; }
    public int ChaptersCount { get; set; }
    public int EnrollmentsCount { get; set; }
}

public class AdminAcademicOverviewViewModel
{
    public int TotalCategories { get; set; }
    public int TotalMajors { get; set; }
    public int TotalSemesters { get; set; }
    public int TotalCourses { get; set; }
    public int PublishedCourses { get; set; }
    public int TotalChapters { get; set; }

    public AcademicSemesterItemViewModel? CurrentSemester { get; set; }
    public List<AcademicCategoryItemViewModel> Categories { get; set; } = new();
    public List<AcademicMajorItemViewModel> Majors { get; set; } = new();
    public List<AcademicSemesterItemViewModel> Semesters { get; set; } = new();
    public List<AcademicCurriculumCourseItemViewModel> Courses { get; set; } = new();
}
