using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace AUBDigitalAcademy.Services.Implementations;

public class AcademicLookupService : IAcademicLookupService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<AcademicLookupService> _logger;

    public AcademicLookupService(
        ApplicationDbContext context,
        ILogger<AcademicLookupService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<bool> IsCourseTeacherAsync(int courseId, string userId)
    {
        if (courseId <= 0 || string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        return await _context.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId && c.TeacherId == userId);
    }

    public async Task<string?> GetCourseTeacherIdAsync(int courseId)
    {
        if (courseId <= 0)
        {
            return null;
        }

        return await _context.Courses
            .AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => c.TeacherId)
            .FirstOrDefaultAsync();
    }

    public Task<int?> ResolveCourseIdFromChapterAsync(int chapterId)
    {
        return chapterId <= 0
            ? Task.FromResult<int?>(null)
            : _context.Chapters.AsNoTracking()
                .Where(ch => ch.Id == chapterId)
                .Select(ch => (int?)ch.CourseId)
                .FirstOrDefaultAsync();
    }

    public Task<int?> ResolveCourseIdFromCourseItemAsync(int id, ItemType? expectedType = null, bool alsoCheckLessonId = false)
    {
        return id <= 0
            ? Task.FromResult<int?>(null)
            : _context.CourseItems.AsNoTracking()
                .Where(ci => (!expectedType.HasValue || ci.Type == expectedType.Value)
                             && (ci.Id == id || (alsoCheckLessonId && ci.Lesson != null && ci.Lesson.Id == id)))
                .Select(ci => (int?)ci.Chapter.CourseId)
                .FirstOrDefaultAsync();
    }

    public Task<int?> ResolveCourseIdFromQuizAsync(int quizOrItemId, bool allowCourseItemId = false)
    {
        return quizOrItemId <= 0
            ? Task.FromResult<int?>(null)
            : _context.Quizzes.AsNoTracking()
                .Where(q => q.Id == quizOrItemId || (allowCourseItemId && q.CourseItemId == quizOrItemId))
                .Select(q => (int?)q.CourseItem.Chapter.CourseId)
                .FirstOrDefaultAsync();
    }

    public Task<int?> ResolveCourseIdFromQuestionAsync(int questionId)
    {
        return questionId <= 0
            ? Task.FromResult<int?>(null)
            : _context.Questions.AsNoTracking()
                .Where(q => q.Id == questionId)
                .Select(q => (int?)q.Quiz.CourseItem.Chapter.CourseId)
                .FirstOrDefaultAsync();
    }

    public Task<int?> GetQuizIdByCourseItemIdAsync(int courseItemId)
    {
        return courseItemId <= 0
            ? Task.FromResult<int?>(null)
            : _context.Quizzes.AsNoTracking()
                .Where(q => q.CourseItemId == courseItemId)
                .Select(q => (int?)q.Id)
                .FirstOrDefaultAsync();
    }

    public async Task PopulateCourseDropdownsAsync(ICourseDropdownOptions model, UserManager<User> userManager)
    {
        model.MajorOptions = await _context.Majors
            .AsNoTracking()
            .OrderBy(m => m.Name)
            .Select(m => new SelectListItem
            {
                Value = m.Id.ToString(),
                Text = $"{m.Name} ({m.Code})"
            })
            .ToListAsync();

        model.SemesterOptions = await _context.Semesters
            .AsNoTracking()
            .OrderByDescending(s => s.StartDate)
            .Select(s => new SelectListItem
            {
                Value = s.Id.ToString(),
                Text = $"{s.Name} ({s.Code})" + (s.IsCurrent ? " [Current]" : "")
            })
            .ToListAsync();

        var teachers = await userManager.GetUsersInRoleAsync("Teacher");
        if (teachers.Any())
        {
            model.TeacherOptions = teachers
                .Where(u => u.IsActive)
                .OrderBy(u => u.FullName)
                .Select(u => new SelectListItem
                {
                    Value = u.Id,
                    Text = $"{u.FullName} ({(string.IsNullOrEmpty(u.UniversityId) ? u.Email : u.UniversityId)})"
                })
                .ToList();
        }
        else
        {
            model.TeacherOptions = await _context.Users
                .AsNoTracking()
                .Where(u => u.IsActive)
                .OrderBy(u => u.FullName)
                .Select(u => new SelectListItem
                {
                    Value = u.Id,
                    Text = $"{u.FullName} ({(string.IsNullOrEmpty(u.UniversityId) ? u.Email : u.UniversityId)})"
                })
                .ToListAsync();
        }

        model.CategoryOptions = await _context.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new SelectListItem
            {
                Value = c.Id.ToString(),
                Text = c.Name
            })
            .ToListAsync();
    }

    public async Task<(bool TeacherExists, bool MajorExists, bool SemesterExists, bool CategoryExists)> ValidateCourseReferencesAsync(
        string? teacherId,
        int majorId,
        int semesterId,
        int? categoryId)
    {
        bool teacherExists = !string.IsNullOrWhiteSpace(teacherId)
            && await _context.Users.AnyAsync(u => u.Id == teacherId);
        bool majorExists = majorId > 0
            && await _context.Majors.AnyAsync(m => m.Id == majorId);
        bool semesterExists = semesterId > 0
            && await _context.Semesters.AnyAsync(s => s.Id == semesterId);
        bool categoryExists = !categoryId.HasValue || categoryId.Value <= 0
            || await _context.Categories.AnyAsync(c => c.Id == categoryId.Value);

        return (teacherExists, majorExists, semesterExists, categoryExists);
    }

    public async Task<CourseAssistantsPayload?> GetCourseAssistantsAsync(int courseId, UserManager<User> userManager)
    {
        var course = await _context.Courses
            .Include(c => c.Teacher)
            .Include(c => c.CourseAssistants)
                .ThenInclude(ca => ca.Assistant)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == courseId);

        if (course == null)
        {
            return null;
        }

        var assistants = course.CourseAssistants.Select(ca => new CourseAssistantEntry
        {
            id = ca.Id,
            assistantId = ca.AssistantId,
            name = ca.Assistant.FullName,
            email = ca.Assistant.Email ?? "",
            universityId = ca.Assistant.UniversityId ?? "N/A",
            canGrade = ca.CanGrade,
            assignedAt = ca.AssignedAt.ToString("MMM dd, yyyy")
        }).ToList();

        var assignedAssistantIds = course.CourseAssistants.Select(ca => ca.AssistantId).ToHashSet();
        var allAssistants = await userManager.GetUsersInRoleAsync("Assistance");
        var availableCandidates = allAssistants
            .Where(u => u.IsActive && !assignedAssistantIds.Contains(u.Id))
            .OrderBy(u => u.FullName)
            .Select(u => new CourseAssistantCandidate
            {
                id = u.Id,
                name = u.FullName,
                email = u.Email ?? "",
                universityId = u.UniversityId ?? ""
            }).ToList();

        return new CourseAssistantsPayload
        {
            CourseId = course.Id,
            CourseCode = course.Code,
            CourseTitle = course.Title,
            TeacherName = course.Teacher?.FullName ?? "Unassigned",
            TeacherEmail = course.Teacher?.Email ?? "",
            Assistants = assistants,
            AvailableCandidates = availableCandidates
        };
    }

    public async Task<AcademicLookupOperationResult> AssignCourseAssistantAsync(int courseId, string assistantId, UserManager<User> userManager)
    {
        var courseExists = await _context.Courses.AnyAsync(c => c.Id == courseId);
        if (!courseExists)
        {
            return new AcademicLookupOperationResult(false, "Course not found.", NotFound: true);
        }

        var assistantUser = await userManager.FindByIdAsync(assistantId);
        if (assistantUser == null || !assistantUser.IsActive)
        {
            return new AcademicLookupOperationResult(false, "Teaching Assistant account not found or inactive.", NotFound: true);
        }

        var isAssistantRole = await userManager.IsInRoleAsync(assistantUser, "Assistance");
        if (!isAssistantRole)
        {
            return new AcademicLookupOperationResult(false, "The selected user does not hold the Assistance role.");
        }

        var alreadyAssigned = await _context.CourseAssistants
            .AnyAsync(ca => ca.CourseId == courseId && ca.AssistantId == assistantId);
        if (alreadyAssigned)
        {
            return new AcademicLookupOperationResult(false, "This Teaching Assistant is already assigned to this course.");
        }

        var assignment = new CourseAssistant
        {
            CourseId = courseId,
            AssistantId = assistantId,
            CanGrade = false, // Newly assigned Assistants default to CanGrade = false
            AssignedAt = DateTime.UtcNow
        };

        _context.CourseAssistants.Add(assignment);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Admin assigned Assistant {AssistantId} to Course {CourseId} (CanGrade=false)", assistantId, courseId);
        return new AcademicLookupOperationResult(true, "Teaching Assistant assigned successfully.");
    }

    public async Task<AcademicLookupOperationResult> UnassignCourseAssistantAsync(int courseId, string assistantId)
    {
        var assignment = await _context.CourseAssistants
            .FirstOrDefaultAsync(ca => ca.CourseId == courseId && ca.AssistantId == assistantId);

        if (assignment == null)
        {
            return new AcademicLookupOperationResult(false, "Teaching Assistant assignment not found.", NotFound: true);
        }

        _context.CourseAssistants.Remove(assignment);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Admin unassigned Assistant {AssistantId} from Course {CourseId}", assistantId, courseId);
        return new AcademicLookupOperationResult(true, "Teaching Assistant unassigned successfully.");
    }

    public async Task<(bool Success, bool NotFound, bool CanGrade, string Message)> ToggleAssistantCanGradeAsync(int courseId, string assistantId, bool canGrade)
    {
        var assignment = await _context.CourseAssistants
            .FirstOrDefaultAsync(ca => ca.CourseId == courseId && ca.AssistantId == assistantId);

        if (assignment == null)
        {
            return (false, true, false, "Teaching Assistant assignment not found.");
        }

        assignment.CanGrade = canGrade;
        await _context.SaveChangesAsync();

        _logger.LogInformation("Admin toggled CanGrade={CanGrade} for Assistant {AssistantId} in Course {CourseId}", canGrade, assistantId, courseId);
        return (true, false, assignment.CanGrade, $"Grading authority {(canGrade ? "granted" : "revoked")}.");
    }

    // Categories
    public Task<List<Category>> GetCategoriesWithMajorsAsync()
    {
        return _context.Categories
            .AsNoTracking()
            .Include(c => c.Majors)
            .OrderBy(c => c.Name)
            .ToListAsync();
    }

    public async Task<AcademicLookupOperationResult> CreateCategoryAsync(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > 100)
        {
            return new AcademicLookupOperationResult(false, "Category name is required and must be 100 characters or fewer.");
        }

        var normalized = trimmed.ToUpperInvariant();
        if (await _context.Categories.AnyAsync(c => c.Name.ToUpper() == normalized))
        {
            return new AcademicLookupOperationResult(false, $"Category '{trimmed}' already exists.");
        }

        _context.Categories.Add(new Category { Name = trimmed });
        await _context.SaveChangesAsync();
        return new AcademicLookupOperationResult(true, $"Category '{trimmed}' created successfully.");
    }

    public async Task<AcademicLookupOperationResult> EditCategoryAsync(int id, string name)
    {
        var category = await _context.Categories.FindAsync(id);
        if (category == null)
        {
            return new AcademicLookupOperationResult(false, "Category not found.", NotFound: true);
        }

        var trimmed = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > 100)
        {
            return new AcademicLookupOperationResult(false, "Category name is required and must be 100 characters or fewer.");
        }

        var normalized = trimmed.ToUpperInvariant();
        if (await _context.Categories.AnyAsync(c => c.Id != id && c.Name.ToUpper() == normalized))
        {
            return new AcademicLookupOperationResult(false, $"Another category named '{trimmed}' already exists.");
        }

        category.Name = trimmed;
        await _context.SaveChangesAsync();
        return new AcademicLookupOperationResult(true, $"Category '{trimmed}' updated successfully.");
    }

    public async Task<AcademicLookupOperationResult> DeleteCategoryAsync(int id)
    {
        var category = await _context.Categories
            .Include(c => c.Majors)
            .FirstOrDefaultAsync(c => c.Id == id);
        if (category == null)
        {
            return new AcademicLookupOperationResult(false, "Category not found.", NotFound: true);
        }

        if (category.Majors.Any())
        {
            return new AcademicLookupOperationResult(false, $"Cannot delete category '{category.Name}' because {category.Majors.Count} major(s) reference it.");
        }

        _context.Categories.Remove(category);
        await _context.SaveChangesAsync();
        return new AcademicLookupOperationResult(true, $"Category '{category.Name}' deleted.");
    }

    // Majors
    public async Task<(List<Major> Majors, List<Category> Categories)> GetMajorsWithCategoriesAsync()
    {
        var majors = await _context.Majors
            .AsNoTracking()
            .Include(m => m.Category)
            .Include(m => m.Courses)
            .OrderBy(m => m.Code)
            .ToListAsync();

        var categories = await _context.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync();

        return (majors, categories);
    }

    public async Task<AcademicLookupOperationResult> CreateMajorAsync(string name, string code, int categoryId)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        var normalizedCode = (code?.Trim() ?? string.Empty).ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(trimmedName) || trimmedName.Length > 100 ||
            string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > 20 || categoryId <= 0)
        {
            return new AcademicLookupOperationResult(false, "Valid major name, code (max 20 chars), and category are required.");
        }

        if (!await _context.Categories.AnyAsync(c => c.Id == categoryId))
        {
            return new AcademicLookupOperationResult(false, "Selected category does not exist.");
        }

        if (await _context.Majors.AnyAsync(m => m.Code.ToUpper() == normalizedCode))
        {
            return new AcademicLookupOperationResult(false, $"Major code '{normalizedCode}' already exists.");
        }

        _context.Majors.Add(new Major { Name = trimmedName, Code = normalizedCode, CategoryId = categoryId });
        await _context.SaveChangesAsync();
        return new AcademicLookupOperationResult(true, $"Major '{normalizedCode} - {trimmedName}' created successfully.");
    }

    public async Task<AcademicLookupOperationResult> EditMajorAsync(int id, string name, string code, int categoryId)
    {
        var major = await _context.Majors.FindAsync(id);
        if (major == null)
        {
            return new AcademicLookupOperationResult(false, "Major not found.", NotFound: true);
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        var normalizedCode = (code?.Trim() ?? string.Empty).ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(trimmedName) || trimmedName.Length > 100 ||
            string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > 20 || categoryId <= 0)
        {
            return new AcademicLookupOperationResult(false, "Valid major name, code (max 20 chars), and category are required.");
        }

        if (!await _context.Categories.AnyAsync(c => c.Id == categoryId))
        {
            return new AcademicLookupOperationResult(false, "Selected category does not exist.");
        }

        if (await _context.Majors.AnyAsync(m => m.Id != id && m.Code.ToUpper() == normalizedCode))
        {
            return new AcademicLookupOperationResult(false, $"Another major with code '{normalizedCode}' already exists.");
        }

        major.Name = trimmedName;
        major.Code = normalizedCode;
        major.CategoryId = categoryId;
        await _context.SaveChangesAsync();
        return new AcademicLookupOperationResult(true, $"Major '{normalizedCode} - {trimmedName}' updated successfully.");
    }

    public async Task<AcademicLookupOperationResult> DeleteMajorAsync(int id)
    {
        var major = await _context.Majors
            .Include(m => m.Courses)
            .FirstOrDefaultAsync(m => m.Id == id);
        if (major == null)
        {
            return new AcademicLookupOperationResult(false, "Major not found.", NotFound: true);
        }

        if (major.Courses.Any())
        {
            return new AcademicLookupOperationResult(false, $"Cannot delete major '{major.Code}' because {major.Courses.Count} course(s) reference it.");
        }

        _context.Majors.Remove(major);
        await _context.SaveChangesAsync();
        return new AcademicLookupOperationResult(true, $"Major '{major.Code}' deleted.");
    }

    // Semesters
    public Task<List<Semester>> GetSemestersWithCoursesAsync()
    {
        return _context.Semesters
            .AsNoTracking()
            .Include(s => s.Courses)
            .OrderByDescending(s => s.StartDate)
            .ToListAsync();
    }

    public async Task<AcademicLookupOperationResult> CreateSemesterAsync(string name, string code, DateTime startDate, DateTime endDate, bool isCurrent)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        var normalizedCode = (code?.Trim() ?? string.Empty).ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(trimmedName) || trimmedName.Length > 50 ||
            string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > 20)
        {
            return new AcademicLookupOperationResult(false, "Valid semester name (max 50 chars) and code (max 20 chars) are required.");
        }

        if (endDate <= startDate)
        {
            return new AcademicLookupOperationResult(false, "End date must be after start date.");
        }

        if (await _context.Semesters.AnyAsync(s => s.Code.ToUpper() == normalizedCode))
        {
            return new AcademicLookupOperationResult(false, $"Semester code '{normalizedCode}' already exists.");
        }

        using var tx = await _context.Database.BeginTransactionAsync();
        if (isCurrent)
        {
            var currentSemesters = await _context.Semesters.Where(s => s.IsCurrent).ToListAsync();
            foreach (var s in currentSemesters) s.IsCurrent = false;
        }

        _context.Semesters.Add(new Semester
        {
            Name = trimmedName,
            Code = normalizedCode,
            StartDate = startDate,
            EndDate = endDate,
            IsCurrent = isCurrent
        });
        await _context.SaveChangesAsync();
        await tx.CommitAsync();

        return new AcademicLookupOperationResult(true, $"Semester '{normalizedCode} - {trimmedName}' created successfully.");
    }

    public async Task<AcademicLookupOperationResult> EditSemesterAsync(int id, string name, string code, DateTime startDate, DateTime endDate, bool isCurrent)
    {
        var semester = await _context.Semesters.FindAsync(id);
        if (semester == null)
        {
            return new AcademicLookupOperationResult(false, "Semester not found.", NotFound: true);
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        var normalizedCode = (code?.Trim() ?? string.Empty).ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(trimmedName) || trimmedName.Length > 50 ||
            string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > 20)
        {
            return new AcademicLookupOperationResult(false, "Valid semester name (max 50 chars) and code (max 20 chars) are required.");
        }

        if (endDate <= startDate)
        {
            return new AcademicLookupOperationResult(false, "End date must be after start date.");
        }

        if (await _context.Semesters.AnyAsync(s => s.Id != id && s.Code.ToUpper() == normalizedCode))
        {
            return new AcademicLookupOperationResult(false, $"Another semester with code '{normalizedCode}' already exists.");
        }

        using var tx = await _context.Database.BeginTransactionAsync();
        if (isCurrent)
        {
            var others = await _context.Semesters.Where(s => s.Id != id && s.IsCurrent).ToListAsync();
            foreach (var s in others) s.IsCurrent = false;
        }

        semester.Name = trimmedName;
        semester.Code = normalizedCode;
        semester.StartDate = startDate;
        semester.EndDate = endDate;
        semester.IsCurrent = isCurrent;
        await _context.SaveChangesAsync();
        await tx.CommitAsync();

        return new AcademicLookupOperationResult(true, $"Semester '{normalizedCode} - {trimmedName}' updated successfully.");
    }

    public async Task<AcademicLookupOperationResult> SetCurrentSemesterAsync(int id)
    {
        var target = await _context.Semesters.FindAsync(id);
        if (target == null)
        {
            return new AcademicLookupOperationResult(false, "Semester not found.", NotFound: true);
        }

        using var tx = await _context.Database.BeginTransactionAsync();
        var all = await _context.Semesters.ToListAsync();
        foreach (var s in all) s.IsCurrent = (s.Id == id);
        await _context.SaveChangesAsync();
        await tx.CommitAsync();

        return new AcademicLookupOperationResult(true, $"'{target.Name}' is now the active current semester.");
    }

    public async Task<AcademicLookupOperationResult> DeleteSemesterAsync(int id)
    {
        var semester = await _context.Semesters
            .Include(s => s.Courses)
            .FirstOrDefaultAsync(s => s.Id == id);
        if (semester == null)
        {
            return new AcademicLookupOperationResult(false, "Semester not found.", NotFound: true);
        }

        if (semester.Courses.Any())
        {
            return new AcademicLookupOperationResult(false, $"Cannot delete semester '{semester.Code}' because {semester.Courses.Count} course(s) reference it.");
        }

        _context.Semesters.Remove(semester);
        await _context.SaveChangesAsync();
        return new AcademicLookupOperationResult(true, $"Semester '{semester.Code}' deleted.");
    }
}
